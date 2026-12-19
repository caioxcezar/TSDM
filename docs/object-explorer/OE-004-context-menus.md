# OE-004 Object Explorer context menus

## 1. ID & name
`OE-004` Object Explorer context menus

## 2. Purpose
Defines the right-click menu of every node type: items, order, separators, submenus, default
action, and what each item does.

## 3. Phase / Priority
Phase 1. Priority: must for server, Databases folder, database, Tables folder, table, view,
stored procedure, function, Logins folder, login, and generic folder/object menus. Should for
the rest.

## 4. Layout
Standard popup menus opened by right-click, Shift+F10 or the Menu key on the selected node.
Right-click first selects the node under the pointer.

## 5. Controls
Each row below is a menu item. `▸` = submenu. `---` = separator. **Bold** = default action
(double-click / Enter).

Evidence: every menu below was captured from the running version 22.12 against a
SQL Server 2025 instance (`docs/reference-captures/context-menus.md`, IDs `C-…`). Object
Explorer menus are classic menus with no icons and no shortcut text, except the Script … as ▸
target submenu. Rows that do not apply to the node are disabled, not hidden. Items of the
reference menus that belong to out-of-scope features (Start PowerShell, Policies, Facets,
Full-Text index, Reports ▸ Custom Reports, Azure items, data-tier applications, encryption and
classification wizards) are dropped; each table says what the reference shows.

The reference marks a default action in **bold** only on some nodes: column, key, check
constraint, trigger, index, statistic, login, user, server role (Properties or Modify), job
(Properties), Job Activity Monitor (View Job Activity) and XEvent Profiler sessions (Launch
Session). Tables, views, procedures and functions have no bold item; double-click expands them.

## 6. Menus & context menus

### 6.1 Server node (C-SERVER)
Reference: Connect... · Disconnect · Register... · --- · New Query · --- · Activity Monitor ·
--- · Start · Stop · Pause · Resume · Restart · --- · Migrate SQL Server · --- · Policies ▸ ·
Facets · --- · Start PowerShell · --- · Reports ▸ (Standard Reports ▸, Custom Reports...) · ---
· Refresh · Properties. No bold item.

| # | Item | Behavior |
| --- | --- | --- |
| 1 | Connect... | DLG-001 (adds another server). |
| 2 | Disconnect | OE-001. |
| 3 | Register... | P2-004; disabled before. |
| --- | | |
| 4 | New Query | New editor on this server, default database. |
| --- | | |
| 5 | Activity Monitor | P2-002; disabled before. |
| --- | | |
| 6 | Reports ▸ | Standard Reports ▸ (P2-016). Custom Reports... is dropped. |
| --- | | |
| 7 | Refresh | Re-reads server facts. |
| 8 | Properties | DLG-003. Not bold: double-click on the server expands it. |

Dropped: Start/Stop/Pause/Resume/Restart (WMI), Migrate SQL Server, Policies, Facets, Start
PowerShell.

### 6.2 Databases folder (C-DATABASES)
Reference: New Database... · --- · Attach... · Restore Database... · Restore Files and
Filegroups... · --- · Filter ▸ · --- · Deploy Data-tier Application... · Import Data-tier
Application... · --- · Start PowerShell · --- · Reports ▸ · --- · Refresh.

| # | Item | Behavior |
| --- | --- | --- |
| 1 | New Database... | DLG-005. |
| --- | | |
| 2 | Attach... | `could`; hidden in phase 1. |
| 3 | Restore Database... | P2-012; disabled before. |
| 4 | Restore Files and Filegroups... | P2-012; disabled before. |
| --- | | |
| 5 | Filter ▸ | Remove Filter, Filter Settings (OE-005). |
| --- | | |
| 6 | Reports ▸ | Hidden: P2-016 gives Standard Reports only to server and database nodes, and Custom Reports... is dropped. |
| --- | | |
| 7 | Refresh | |

System Databases folder (C-SYSDATABASES): Restore Database..., Restore Files and Filegroups...,
---, Reports ▸, ---, Refresh. Database Snapshots folder (C-SNAPSHOTS): Reports ▸, ---, Refresh.

### 6.3 Database node (user database) (C-DATABASE)
Version 22 menu (captured), in order: New Database... · New Query · Script Database as ▸ · ---
· Tasks ▸ · --- · Policies ▸ · Facets · --- · Start PowerShell · --- · Azure SQL Managed Instance
link ▸ · --- · Reports ▸ · --- · Rename · Delete · --- · Refresh · Properties. TSDM drops
Policies, Facets, Start PowerShell and the cloud link:

| # | Item | Behavior |
| --- | --- | --- |
| 1 | New Database... | DLG-005. |
| 2 | New Query | Editor with this database selected (documented). |
| 3 | Script Database as ▸ | OE-006: CREATE To, DROP To, DROP And CREATE To. |
| --- | | |
| 4 | Tasks ▸ | Submenu 6.3.1. |
| --- | | |
| 5 | Reports ▸ | Standard Reports ▸ (P2-016). Custom Reports... is dropped. |
| --- | | |
| 6 | Rename | In-place edit; runs `ALTER DATABASE … MODIFY NAME`. |
| 7 | Delete | DLG-011. |
| --- | | |
| 8 | Refresh | |
| 9 | Properties | DLG-004. |

System databases: same menu without Rename and Delete; Tasks limited to Back Up, Shrink,
Generate Scripts. Double-click on a database expands it.

#### 6.3.1 Database ▸ Tasks (C-DATABASE-TASKS)
Version 22 submenu (captured), in order: Detach... · --- · Take Offline · Bring Online · --- ·
Always Encrypted Wizard... · --- · Data Discovery and Classification ▸ · --- · Shrink ▸
(Database, Files) · --- · Back Up... · Restore ▸ (Database..., Files and Filegroups...,
Transaction Log..., Page...) · --- · Mirror... · Launch Database Mirroring Monitor... · Ship
Transaction Logs... · --- · Generate Scripts... · Generate In-Memory OLTP Migration Checklists ·
--- · Extract Data-tier Application... · Deploy Database to Microsoft Azure SQL Database... ·
Export Data-tier Application... · Register as Data-tier Application... · Upgrade Data-tier
Application... · Delete Data-tier Application... · --- · Schema Compare · Create Project from
Database... · --- · Import Flat File... · Import Data... · Export Data... · Copy Database... ·
--- · Manage Database Encryption... · --- · Database Upgrade ▸. Take Offline and Bring Online
are mutually exclusive (one is disabled); Restore ▸ Transaction Log... is disabled when the
database has no backup.

TSDM keeps:

| # | Item | Behavior |
| --- | --- | --- |
| 1 | Detach... | `could`: confirmation dialog listing the database with Drop Connections and Update Statistics check boxes; runs `sp_detach_db`. Hidden in phase 1. |
| --- | | |
| 2 | Take Offline | Confirmation with a "Drop all active connections" check box; runs `ALTER DATABASE … SET OFFLINE [WITH ROLLBACK IMMEDIATE]`. Disabled when offline. `should`. |
| 3 | Bring Online | Runs `ALTER DATABASE … SET ONLINE`. Disabled when online. `should`. |
| --- | | |
| 4 | Shrink ▸ | Database, Files (no ellipsis in the reference; `could`). |
| --- | | |
| 5 | Back Up... | P2-011. |
| 6 | Restore ▸ | Database..., Files and Filegroups..., Transaction Log... (P2-012). |
| --- | | |
| 7 | Generate Scripts... | DLG-009. |
| --- | | |
| 8 | Import Flat File... | P2-009. |
| 9 | Import Data... | P2-010 (flat-file source). |
| 10 | Export Data... | P2-010 (flat-file destination). |

Dropped: encryption and classification wizards, mirroring, log shipping, in-memory checklists,
data-tier applications, cloud deploy, database projects, schema compare, Copy Database,
encryption management, Database Upgrade, Restore ▸ Page... (out of scope).

### 6.4 Tables folder (C-TABLES)
Reference: New ▸ (Table..., Memory Optimized Table..., Temporal Table ▸ System-Versioned
Table..., Ledger Table ▸ Updatable / Append-Only Ledger Table..., Graph Table ▸ Node / Edge
Table..., External Table..., File Table...) · --- · Filter ▸ · --- · Start PowerShell · --- ·
Reports ▸ (Custom Reports... only) · --- · Refresh.

| # | Item | Behavior |
| --- | --- | --- |
| 1 | New ▸ | `Table...` (DLG-008). The special table kinds are not carried over. |
| --- | | |
| 2 | Filter ▸ | `Remove Filter` (disabled when no filter), `Filter Settings` (no ellipsis). |
| --- | | |
| 3 | Refresh | |

Other object folders follow the same shape: `New <Type>...` (or `New ▸`), `---`, `Filter ▸`,
`---`, `Refresh`. Captured variants:

| Folder | Reference items (dropped items omitted) |
| --- | --- |
| Views (C-VIEWS) | New View..., Filter ▸, Refresh |
| Stored Procedures (C-PROCS) | New ▸ (Stored Procedure..., Natively Compiled Stored Procedure...), Filter ▸, Refresh |
| Functions (C-FUNCTIONS) | New ▸ (Inline Table-valued Function..., Multi-statement Table-valued Function..., Scalar-valued Function...), Refresh — no Filter |
| Table-valued Functions (C-TVFS) | New Inline Table-valued Function..., New Multi-statement Table-valued Function..., Filter ▸, Refresh |
| Scalar-valued Functions (C-SCALARS) | New Scalar-valued Function..., Filter ▸, Refresh |
| Programmability (C-PROGRAMMABILITY) | Refresh |

TSDM drops Natively Compiled Stored Procedure. For types without a designer, `New <Type>...`
opens a query editor containing a CREATE template for that type (see OE-006 §9, "new object
templates").

### 6.5 Table node (C-TABLE)
Reference: New Table... · Design · Select Top 1000 Rows · Edit Top 200 Rows · Script Table as ▸ ·
View Dependencies · Memory Optimization Advisor · --- · Always Encrypted Wizard... · --- ·
Full-Text index ▸ · --- · Storage ▸ (Create Partition..., Manage Partition..., Manage
Compression...) · --- · Policies ▸ · Facets · --- · Start PowerShell · --- · Reports ▸ · --- ·
Rename · Delete · --- · Refresh · Properties. No bold item.
| # | Item | Behavior |
| --- | --- | --- |
| 1 | New Table... | DLG-008 (empty). |
| 2 | Design | DLG-008 for this table. |
| 3 | Select Top 1000 Rows | OE-007. The number follows the option value. |
| 4 | Edit Top 200 Rows | OE-007. |
| 5 | Script Table as ▸ | OE-006. |
| 6 | View Dependencies | Dependencies dialog (6.12). |
| --- | | |
| 7 | Storage ▸ | `Manage Compression...` — `could`; hidden in phase 1. Partition items are dropped. |
| --- | | |
| 8 | Rename | In-place edit; `EXEC sp_rename`. |
| 9 | Delete | DLG-011. |
| --- | | |
| 10 | Refresh | |
| 11 | Properties | DLG-006. |

Default action on double-click: expand. (No bold item; Enter on a collapsed table expands it.)
System tables: no Design, Rename, Delete. Rows whose dialog or action is not built yet (New Table...,
Design and the other DLG-008 rows, Edit Top n Rows, index and trigger actions) stay in the menu and are
disabled until their feature registers its command.

### 6.6 Table child folders and items (C-COLUMNS … C-STATISTIC)
TSDM rows below are the captured reference menus minus Always Encrypted Wizard, Start
PowerShell, Policies, Facets and Reports.

| Node | Items |
| --- | --- |
| Columns folder | New Column... (opens DLG-008 with the caret on a new row), ---, Refresh. Under a view: Refresh only † |
| Column (incl. key column) | New Column..., Modify (DLG-008 with this column selected), ---, Rename, Delete, ---, Refresh, **Properties** (read-only property grid: name, type, length, precision, scale, nullable, identity, computed text, collation, default). A view column shows Refresh, **Properties** only † |
| Keys folder | New Foreign Key... (DLG-008 ▸ Relationships), ---, Refresh |
| Primary key | Script Key as ▸, **Modify** (DLG-008 ▸ Indexes/Keys), ---, Rename, Delete, ---, Refresh |
| Unique key | Script Constraint as ▸ (sic: the reference uses "Constraint" here), **Modify**, ---, Rename, Delete, ---, Refresh |
| Foreign key | New Foreign Key..., Script Key as ▸, **Modify** (DLG-008 ▸ Relationships), ---, Rename, Delete, ---, Refresh |
| Constraints folder | New Constraint... (DLG-008 ▸ Check Constraints), ---, Refresh |
| Check constraint | New Constraint..., Script Constraint as ▸, **Modify**, ---, Rename, Delete, ---, Refresh |
| Default constraint | Script Constraint as ▸, ---, Rename, Delete, ---, Refresh (no Modify, no default action) |
| Triggers folder | New Trigger... (template in editor), ---, Refresh |
| Trigger | New Trigger..., **Modify** (ALTER script in editor), Script Trigger as ▸, View Dependencies, Enable, Disable (the one matching the current state is disabled), ---, Delete, ---, Refresh |
| Indexes folder (C-INDEXES) | New Index ▸, Rebuild All, Reorganize All, Disable All, ---, Filter ▸, ---, Refresh |
| Index (C-INDEX-*) | New Index ▸, Script Index as ▸, Rebuild, Reorganize, Disable, ---, Rename, Delete, ---, Refresh, **Properties** (read-only grid). The reference's `Recreate as Columnstore` (disabled, clustered index only) is dropped. On a disabled index, Reorganize and Disable are disabled † |
| Statistics folder | New Statistics... (template), ---, Refresh |
| Statistic | New Statistics..., Script Statistic as ▸ (disabled for index statistics), ---, Delete (disabled for index statistics), ---, Refresh, **Properties** (read-only grid) |

New Index ▸ (C-INDEX-NEW) in the reference: Clustered Index..., Non-Clustered Index...,
Primary XML Index..., Secondary XML Index..., Spatial Index..., Clustered Columnstore Index...,
Non-Clustered Columnstore Index..., Vector Index..., JSON Index...; items that cannot apply are
disabled (Clustered Index... when the table already has one; XML/Spatial items without such a
column). TSDM keeps Clustered Index..., Non-Clustered Index..., Clustered Columnstore Index...,
Non-Clustered Columnstore Index..., with the same disabling rule: Clustered Index... and Clustered
Columnstore Index... are disabled when the table's loaded Indexes folder already lists a clustered
index (an unloaded folder counts as none †). Each opens a CREATE INDEX template on the owning table in
a new editor; the reference's New Index dialog is `could`. An index statistic is a `sys.stats` row
whose `stats_id` matches an `index_id` of the same object.

Rebuild / Reorganize / Disable show a confirmation identifying the index or the owning table
for an All action, then run `ALTER INDEX` with progress and a Cancel button in the task dialog.
All actions cover the table's indexes regardless of the folder filter. SQL Server reports
operations it cannot perform, such as reorganizing a disabled index. TSDM refreshes the
affected folder after execution so the displayed state reflects the server.

### 6.7 View node (C-VIEW)
New View... (template in editor) · Design (present in the reference; hidden in TSDM because the
View Designer is out of scope) · Select Top 1000 Rows · Edit Top 200 Rows · Script View as ▸ ·
View Dependencies · --- · Rename · Delete · --- · Refresh · Properties (read-only grid). The
reference also shows Full-Text index ▸ (disabled), Policies, Facets, Start PowerShell, Reports.
No bold item. System views have no Rename or Delete †.

### 6.8 Stored procedure node (C-PROC)
Reference order: New Stored Procedure... · Modify · Execute Stored Procedure... · Script Stored
Procedure as ▸ · View Dependencies · Native Compilation Advisor · --- · Policies ▸ · Facets ·
--- · Start PowerShell · --- · Reports ▸ · --- · Rename · Delete · --- · Refresh · Properties.
No bold item: double-click expands the procedure to its Parameters folder (OE-002).

| # | Item | Behavior |
| --- | --- | --- |
| 1 | New Stored Procedure... | CREATE PROCEDURE template in a new editor. |
| 2 | Modify | New editor with the ALTER script (OE-006, ALTER To ▸ New Query Editor Window). |
| 3 | Execute Stored Procedure... | Dialog with a grid of parameters (Parameter, Data Type, Output Parameter, Pass Null Value check, Value); OK opens an editor with a generated `EXEC` batch and runs it. `should`. See 6.8.1. |
| 4 | Script Stored Procedure as ▸ | OE-006. |
| 5 | View Dependencies | 6.12. |
| --- | | |
| 6 | Rename | |
| 7 | Delete | DLG-011. |
| --- | | |
| 8 | Refresh | |
| 9 | Properties | Read-only grid + Permissions page (`could`). |

#### 6.8.1 Execute Stored Procedure dialog
Title `Execute Procedure - <schema.name>`. The grid lists the parameters in declaration order;
Output Parameter shows `Yes` or `No`. Checking Pass Null Value disables Value. A table-valued
parameter has no Value or Pass Null Value: the batch declares an empty table variable of its type †.
A procedure without parameters shows `This procedure has no parameters.` OK opens a new editor
connected to the procedure's database, inserts the batch (unsaved, not marked modified) and runs it;
Cancel does nothing. A parameter read failure shows an error and no dialog.

Generated batch †:
```
USE [<db>]
GO

DECLARE @return_value int,
        @<output or table-valued parameter> <type>

SELECT @<output> = <value>            -- only for outputs with a value

EXEC @return_value = [<schema>].[<name>]
        @<input> = <value>,
        @<output> = @<output> OUTPUT,
        @<table-valued> = @<table-valued>

SELECT @<output> AS N'@<output>'      -- one per output parameter

SELECT 'Return Value' = @return_value

GO
```
Values †: Pass Null Value gives `NULL`; a blank input value omits the argument so the default
applies (or the server reports the missing parameter); `nchar`, `nvarchar`, `ntext`, `sysname` and
`xml` values become `N'…'`; `char`, `varchar`, `text`, date and time types, `uniqueidentifier`,
`sql_variant` and the spatial/hierarchy types become `'…'`; quotes are doubled; any other type is
inserted as typed. Alias types use their base type.

### 6.9 Function node (C-TVF, C-SCALAR)
Table-valued function: New Inline Table-valued Function... · New Multi-statement Table-valued
Function... · Modify · Script Function as ▸ · View Dependencies · --- · Rename · Delete · --- ·
Refresh · Properties.
Scalar function: Scalar-valued Function... (the reference label has no "New") · Modify · Script
Function as ▸ · View Dependencies · --- · Rename · Delete · --- · Refresh · Properties. TSDM labels
the first row `New Scalar-valued Function...` for consistency. The reference's Native Compilation
Advisor, Policies, Facets, Start PowerShell and Reports are dropped. No bold item.

### 6.10 Security nodes (C-SRVSECURITY … C-USER)
| Node | Items |
| --- | --- |
| Server Security folder | New ▸ (Login..., Server Role..., Credential..., Audit..., Server Audit Specification...), ---, Refresh. TSDM keeps Login... and Server Role...; the others are dropped. |
| Logins folder | New Login... (DLG-007), Filter ▸, ---, Refresh |
| Login | New Login..., Script Login as ▸ (CREATE To, DROP To, DROP And CREATE To), ---, Rename, Delete, ---, Refresh, **Properties** (DLG-007) |
| Server Roles folder | New Server Role... (template), Filter ▸, ---, Refresh |
| Server role | New Server Role..., Script Server Role as ▸, ---, Rename (user-defined only in TSDM), Delete (user-defined only; fixed roles show no Delete row), ---, Refresh, **Properties** (members list, read-only in phase 1) |
| Database Security folder | New ▸ (User..., Database Role..., Application Role..., Schema..., Column Master Key..., Column Encryption Key..., Database Audit Specification..., Security Policy...), ---, Refresh. TSDM keeps User..., Database Role..., Schema.... |
| Users folder | New User... (template in editor; dialog is `could`), Filter ▸, ---, Refresh |
| User | New User..., Script User as ▸, ---, Rename, Delete, ---, Refresh, **Properties** (read-only grid) |
| Database Roles folder | New ▸ (New Database Role..., New Application Role...), ---, Refresh. TSDM keeps New Database Role.... |
| Database role | New Database Role..., Script Database Role as ▸, Delete, ---, Refresh, **Properties** |
| Schemas folder | New Schema... (template), Filter ▸, ---, Refresh |
| Schema | Script Schema as ▸, Delete, ---, Refresh, **Properties** |

Database role and schema node menus were not captured; they follow the user pattern.

### 6.11 Other nodes
| Node | Items |
| --- | --- |
| Any "list only" folder | Refresh |
| Backup device, linked server, server DDL trigger | Refresh. Script As is deferred until these object types have scripting support. |
| Other "list only" objects with scripting support | Script `<Type>` as ▸ (CREATE To, DROP To), ---, Refresh |
| Synonym | New Synonym..., Script Synonym as ▸, Delete, ---, Refresh, Properties |
| User-defined type / table type / sequence | New …, Script … as ▸, View Dependencies, Delete, ---, Refresh |
| Extended Events session | Start Session, Stop Session (P2-014; the row matching the current state is disabled), ---, Script Session as ▸, ---, Refresh (OE-002 §3–4). Watch Live Data and Delete are part of P2-014. |
| XEvent Profiler node (C-XEVENT) | Refresh (Reports dropped) |
| XEvent Profiler session `Standard` / `TSQL` (C-XEVENT-SESSION) | Stop Session, **Launch Session**, ---, Refresh (P2-014) |
| Server Objects (C-SERVEROBJECTS) | New ▸, ---, Refresh |
| Management (C-MANAGEMENT) | Back Up... (P2-011), Generate Scripts... (DLG-009), Import Data..., Export Data... (P2-010), ---, Refresh. The reference also lists Copy Database.... |
| Replication, Always On High Availability, Integration Services Catalogs | Not shown in TSDM (out of scope). Expanding Always On on an instance without the feature shows MSG-ALWAYSON-DISABLED in the reference. |
| SQL Server Agent (C-AGENT) | New ▸ (Job..., Schedule..., Operator..., Alert...), ---, Refresh, Properties (P2-013). The reference's Multi Server Administration ▸ and Start/Stop/Restart are dropped. |
| Jobs folder (C-JOBS) | New Job..., ---, Manage Schedules, Manage Job Categories, ---, View History, ---, Filter ▸, ---, Refresh (P2-013; Migrate SSIS Jobs to ADF dropped) |
| Job (C-JOB) | New Job..., ---, Start Job at Step..., Stop Job, ---, Script Job as ▸, View History, Enable, Disable, ---, Rename, Delete, ---, Refresh, **Properties** (P2-013) |
| Job Activity Monitor (C-JOBACTIVITY) | **View Job Activity**, ---, Refresh |
| Error Logs folder | Refresh |
| Error log entry | **View Log** (also the double-click action). Opens the log read-only in a document tab titled `<server> - Error Log - <Current or Archive #n>`, one line per entry (`yyyy-MM-dd HH:mm:ss.ff  <source>  <message>`). The filter box keeps entries whose date, source or message contains the text, ignoring case, and the status shows `<shown> of <total> entries`. Viewing a log that is already open activates its tab; closing the tab cancels the read; a read failure is shown in the tab. |
| System folders (System Tables, …) | Filter ▸, ---, Refresh |

### 6.12 View Dependencies dialog
```
+-- Object Dependencies - <schema.name> ------------------------- [X] +
| (•) Objects that depend on [<name>]                                 |
| ( ) Objects on which [<name>] depends                               |
| Dependencies                                                        |
| +-----------------------------------------------------------------+ |
| | ⊟ ▦ Sales.Customer                                              | |
| |   ⊞ ▤ Sales.vCustomer                                           | |
| |   ⊞ ƒ dbo.uspGetCustomer                                        | |
| +-----------------------------------------------------------------+ |
| Selected object                                                     |
|   Name:            [dbo].[uspGetCustomer]                           |
|   Type:            Stored procedure                                 |
|   Dependency type: Schema-bound dependency                          |
|                                                    [ OK ] [ Help ]  |
+---------------------------------------------------------------------+
```
Radio buttons switch the tree direction. Selecting a tree node fills Name, Type and Dependency
type (`Schema-bound dependency`, `Non-schema-bound dependency`, `Unresolved Entity`). Read-only.

## 7. Behavior
1. Menus are built from the node type; items needing permissions the login lacks stay enabled
   and the server error is shown on use †.
2. Items whose feature is not yet implemented are disabled (phase 2) or hidden (`could`), as
   stated per row.
3. **Rename.** F2 or the menu item starts in-place editing of the name part only (schema is not
   editable). Enter commits, Esc cancels. Option "Prompt to confirm the renaming of schema
   objects" (default true): a confirmation appears when the rename was started by slow
   double-click/F2 but not when started from the context menu (documented wording). Empty or
   unchanged name cancels silently. Server errors are shown and the old name restored.
4. **Delete** always goes through DLG-011.
5. **New `<Type>`... templates** open a new connected query editor in the node's database with
   placeholders in `<name, type, default>` form, ready for Ctrl+Shift+M (P2-003). Before P2-003
   exists, placeholders are replaced by plain example names.
6. After a successful action that changes the object list, the parent folder refreshes.
7. Enable/Disable on triggers runs `ENABLE TRIGGER` / `DISABLE TRIGGER … ON <table>`.

## 8. Keyboard shortcuts
Shift+F10 / Menu key open the menu; F2 Rename; Del Delete; F5 Refresh; Enter default action;
Alt+Enter Properties (TSDM addition; the reference's Object Explorer menus show no shortcut text).

## 9. SQL it runs
| Action | Statement |
| --- | --- |
| Rename table/column/index/etc. | `EXEC sp_rename N'<schema>.<old>', N'<new>'[, N'COLUMN' | N'INDEX']` |
| Rename database | `ALTER DATABASE [<old>] MODIFY NAME = [<new>]` |
| Rename login | `ALTER LOGIN [<old>] WITH NAME = [<new>]` |
| Take offline / online | `ALTER DATABASE [<db>] SET OFFLINE [WITH ROLLBACK IMMEDIATE]` / `SET ONLINE` |
| Index maintenance | `ALTER INDEX { [<ix>] or ALL } ON [<s>].[<t>] { REBUILD, REORGANIZE, or DISABLE }` |
| Trigger state | `ENABLE | DISABLE TRIGGER [<s>].[<tr>] ON [<s>].[<t>]` |
| XEvent session | `ALTER EVENT SESSION [<n>] ON SERVER STATE = START | STOP` |
| Dependencies (dependents) | `SELECT … FROM sys.dm_sql_referencing_entities(N'<s.o>', 'OBJECT')` recursively, joined to `sys.objects`; schema-bound flag from `sys.sql_expression_dependencies.is_schema_bound_reference` |
| Dependencies (dependencies) | `SELECT … FROM sys.sql_expression_dependencies WHERE referencing_id = OBJECT_ID(N'<s.o>')` recursively |
| Error log text | `EXEC sys.xp_readerrorlog <n>, 1` |
| Execute Stored Procedure parameters | `SELECT … FROM sys.all_parameters JOIN sys.types … WHERE object_id = @id AND parameter_id > 0` plus `OBJECT_DEFINITION(@id)` for T-SQL defaults; batch in 6.8.1 |

## 10. Linux adaptation
"Start PowerShell" and service control items do not exist. No replacement.

## 11. Acceptance criteria
- [ ] Right-clicking a table shows: New Table..., Design, Select Top 1000 Rows, Edit Top 200 Rows, Script Table as ▸, View Dependencies, ---, Rename, Delete, ---, Refresh, Properties.
- [ ] Right-clicking the Tables folder shows New ▸, Filter ▸, ---, Refresh; Filter ▸ shows Remove Filter (disabled without a filter) and Filter Settings.
- [ ] Right-clicking a user database shows New Database..., New Query, Script Database as ▸, Tasks ▸, Rename, Delete, Refresh, Properties in that order.
- [ ] Database ▸ Tasks shows Take Offline, Bring Online, ---, Shrink ▸, ---, Back Up..., Restore ▸, ---, Generate Scripts..., ---, Import Flat File..., Import Data..., and Export Data... in that order. Generate Scripts... opens DLG-009 for that database.
  Import Flat File... opens the source and preview steps of P2-009 for online, writable user
  databases. Import Data... (online, writable databases) and Export Data... (online databases) open
  the P2-010 wizard with that database as destination or source.
- [ ] Right-clicking an Indexes folder shows New Index ▸, Rebuild All, Reorganize All, Disable All, ---, Filter ▸, ---, Refresh.
- [ ] System databases have no Rename or Delete.
- [ ] Double-clicking a stored procedure expands it to its Parameters folder; Modify opens an editor containing its ALTER PROCEDURE script.
- [ ] Bold default items appear exactly on the node types listed in section 5 (for example Properties on a column, Modify on a trigger) and on no others.
- [ ] Script … as ▸ always lists all ten rows (CREATE, ALTER, CREATE OR ALTER, DROP, DROP And CREATE, SELECT, INSERT, UPDATE, DELETE, EXECUTE To) with the inapplicable ones disabled.
- [ ] Double-clicking a login opens its Properties dialog.
- [ ] Renaming a table with F2 runs `sp_rename` and the node shows the new name; a server error restores the old name and shows the message.
- [ ] Changing the option to 500 makes the table menu read "Select Top 500 Rows".
- [ ] View Dependencies lists dependents and switches to dependencies with the second radio button.
- [ ] No menu contains PowerShell, Policies, Facets or Azure items.

## 12. Dependencies
OE-001, OE-002, OE-005, OE-006, OE-007, DLG-003…DLG-009, DLG-011.

## 13. Sources
- Reference captures (version 22.12, 2026-11-16): `docs/reference-captures/context-menus.md` — C-SERVER, C-SERVER-REPORTS-STD, C-DATABASES, C-SYSDATABASES, C-SNAPSHOTS, C-DATABASE, C-DATABASE-SCRIPT, C-DATABASE-TASKS, C-TABLES, C-TABLES-NEW, C-TABLES-FILTER, C-TABLE, C-TABLE-SCRIPT, C-TABLE-STORAGE, C-COLUMNS … C-STATISTICS, C-COLUMN, C-KEY-PK, C-KEY-UQ, C-KEY-FK, C-CONSTRAINT-CK, C-CONSTRAINT-DF, C-INDEX-PK/UQ/NC, C-INDEX-NEW, C-STATISTIC, C-TRIGGER, C-VIEWS, C-VIEW, C-PROCS, C-PROC, C-FUNCTIONS, C-TVFS, C-TVF, C-SCALARS, C-SCALAR, C-DBSECURITY, C-USERS, C-USER, C-DBROLES, C-SRVSECURITY, C-LOGINS, C-LOGIN, C-SRVROLES, C-SRVROLE, C-SERVEROBJECTS, C-MANAGEMENT, C-AGENT, C-JOBS, C-JOB, C-JOBACTIVITY, C-XEVENT, C-XEVENT-SESSION; `messages.md` MSG-ALWAYSON-DISABLED.
- https://learn.microsoft.com/ssms/object/manage-objects-by-using-object-explorer
- https://learn.microsoft.com/ssms/tutorials/scripting-ssms (screenshot `scripttable.png`: full table menu and Script submenu; Tasks items; XEvent session items)
- https://learn.microsoft.com/ssms/tutorials/ssms-tricks (screenshot `filter-settings.png`: Tables folder menu)
- https://learn.microsoft.com/ssms/object/object-dependencies
- https://learn.microsoft.com/ssms/object/delete-objects
- https://learn.microsoft.com/ssms/menu-help/options-sql-server-object-explorer-commands (rename prompt, Top n values)
- https://learn.microsoft.com/sql/relational-databases/import-export/import-flat-file-wizard (Tasks ▸ Import Flat File position)
- https://learn.microsoft.com/sql/integration-services/import-export-data/start-the-sql-server-import-and-export-wizard (Tasks ▸ Import Data / Export Data)
- Screenshots in `research/screenshots/`: `object-explorer.png` (database menu and Tasks), `11548_sql-server-management-studio-22-download-install-and-configure-16.webp` (Indexes menu).
