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

Evidence: the source shows four menus completely: the table node and the Tables folder
(version 21 screenshots) and the database node with its Tasks submenu and the Indexes folder
(version 22 screenshots `research/screenshots/object-explorer.png`,
`11548_…-16.webp`). It mentions single items of others (New Query on server and database; Register; Tasks ▸ Back Up, Shrink ▸ Files,
Generate Scripts, Import Flat File; Script Database As; Start/Delete on XEvent sessions; View
Dependencies; Filter). Items of the reference menus that belong to out-of-scope features
(Start PowerShell, Policies, Facets, Full-Text index, Reports ▸ Custom Reports, Azure items) are
dropped. Everything not named in this paragraph is `UNSPECIFIED (OQ-011)` and marked †.

## 6. Menus & context menus

### 6.1 Server node
| # | Item | Behavior |
| --- | --- | --- |
| 1 | Connect... | DLG-001 (adds another server). |
| 2 | Disconnect | OE-001. |
| --- | | |
| 3 | Register... † | P2-004; disabled before. |
| --- | | |
| 4 | New Query | New editor on this server, default database. |
| 5 | Activity Monitor | P2-002; disabled before. |
| --- | | |
| 6 | Reports ▸ | P2-016; hidden before. |
| --- | | |
| 7 | Refresh | Re-reads server facts. |
| 8 | **Properties** | DLG-003. |

Dropped: Start/Stop/Pause/Resume/Restart, Policies, Facets, Start PowerShell, Azure items.

### 6.2 Databases folder
| # | Item | Behavior |
| --- | --- | --- |
| 1 | New Database... | DLG-005. |
| 2 | Attach... † | `could`; hidden in phase 1. |
| 3 | Restore Database... | P2-012; disabled before. |
| --- | | |
| 4 | Filter ▸ | Filter Settings, Remove Filter (OE-005). |
| --- | | |
| 5 | Refresh | |

### 6.3 Database node (user database)
Version 22 menu (screenshot), in order: New Database... · New Query · Script Database as ▸ · ---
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
| 5 | Reports ▸ | P2-016; hidden before. |
| --- | | |
| 6 | Rename | In-place edit; runs `ALTER DATABASE … MODIFY NAME`. |
| 7 | Delete | DLG-011. |
| --- | | |
| 8 | Refresh | |
| 9 | Properties | DLG-004. |

System databases: same menu without Rename and Delete; Tasks limited to Back Up, Shrink,
Generate Scripts. Double-click on a database expands it.

#### 6.3.1 Database ▸ Tasks
Version 22 submenu (screenshot), in order: Detach... · --- · Take Offline · Bring Online · --- ·
Always Encrypted Wizard... · Data Discovery and Classification ▸ · --- · Shrink ▸ · --- ·
Back Up... · Restore ▸ · --- · Mirror... · Launch Database Mirroring Monitor... · Ship
Transaction Logs... · --- · Generate Scripts... · Generate In-Memory OLTP Migration Checklists ·
--- · Extract Data-tier Application... · Deploy Database to Microsoft Azure SQL Database... ·
Export Data-tier Application... · Register as Data-tier Application... · Upgrade Data-tier
Application... · Delete Data-tier Application... · Create Project from Database... · Import Flat
File... · (Import Data..., Export Data... follow; documented on the wizard pages, cut off in the
screenshot). Take Offline and Bring Online are mutually exclusive (one is disabled).

TSDM keeps:

| # | Item | Behavior |
| --- | --- | --- |
| 1 | Detach... | `could`: confirmation dialog listing the database with Drop Connections and Update Statistics check boxes; runs `sp_detach_db`. Hidden in phase 1. |
| --- | | |
| 2 | Take Offline | Confirmation with a "Drop all active connections" check box; runs `ALTER DATABASE … SET OFFLINE [WITH ROLLBACK IMMEDIATE]`. Disabled when offline. `should`. |
| 3 | Bring Online | Runs `ALTER DATABASE … SET ONLINE`. Disabled when online. `should`. |
| --- | | |
| 4 | Shrink ▸ | Database..., Files... (`could`). |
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
data-tier applications, cloud deploy, database projects (out of scope).

### 6.4 Tables folder (from the reference screenshot, minus dropped items)
| # | Item | Behavior |
| --- | --- | --- |
| 1 | New ▸ | `Table...` (DLG-008). The reference submenu also lists special table kinds; not carried over. |
| 2 | Filter ▸ | `Remove Filter` (disabled when no filter), `Filter Settings`. |
| --- | | |
| 3 | Refresh | |

Views, Stored Procedures, Functions, Synonyms, Users, Schemas, Logins and other object folders
follow the same shape: `New <Type>...` (or `New ▸`), `Filter ▸`, `---`, `Refresh`. For types
without a designer, `New <Type>...` opens a query editor containing a CREATE template for that
type (see OE-006 §9, "new object templates").

### 6.5 Table node (from the reference screenshot, minus dropped items)
| # | Item | Behavior |
| --- | --- | --- |
| 1 | New Table... | DLG-008 (empty). |
| 2 | Design | DLG-008 for this table. |
| 3 | Select Top 1000 Rows | OE-007. The number follows the option value. |
| 4 | Edit Top 200 Rows | OE-007. |
| 5 | Script Table as ▸ | OE-006. |
| 6 | View Dependencies | Dependencies dialog (6.12). |
| --- | | |
| 7 | Storage ▸ † | `Manage Compression...` — `could`; hidden in phase 1. |
| --- | | |
| 8 | Rename | In-place edit; `EXEC sp_rename`. |
| 9 | Delete | DLG-011. |
| --- | | |
| 10 | Refresh | |
| 11 | Properties | DLG-006. |

Default action on double-click: expand. (No bold item; Enter on a collapsed table expands it.)
System tables: no Design, Rename, Delete.

### 6.6 Table child folders and items †
| Node | Items |
| --- | --- |
| Columns folder | New Column... (opens DLG-008 with the caret on a new row), ---, Refresh |
| Column | Modify (DLG-008 with this column selected), Rename, Delete, ---, Refresh, **Properties** (read-only property grid: name, type, length, precision, scale, nullable, identity, computed text, collation, default) |
| Keys folder | New Foreign Key... (DLG-008 ▸ Relationships), ---, Refresh |
| Key | Modify, Script Key as ▸, Rename, Delete, ---, Refresh |
| Constraints folder | New Constraint... (DLG-008 ▸ Check Constraints), ---, Refresh |
| Constraint | Modify, Script Constraint as ▸, Rename, Delete, ---, Refresh |
| Triggers folder | New Trigger... (template in editor), ---, Refresh |
| Trigger | **Modify** (ALTER script in editor), Script Trigger as ▸, View Dependencies, ---, Enable / Disable, Delete, ---, Refresh |
| Indexes folder | Version 22 screenshot: New Index ▸ (Clustered Index..., Non-Clustered Index..., Primary XML Index..., Secondary XML Index..., Spatial Index..., Clustered Columnstore Index..., Non-Clustered Columnstore Index..., Vector Index...) · Rebuild All · Reorganize All · Disable All · --- · Filter ▸ · --- · Start PowerShell · --- · Reports ▸ · --- · Refresh. TSDM keeps New Index ▸ (Clustered Index..., Non-Clustered Index..., Clustered Columnstore Index..., Non-Clustered Columnstore Index...; items that cannot apply are disabled, e.g. Clustered Index... when the table already has one), Rebuild All, Reorganize All, Disable All, ---, Filter ▸, ---, Refresh. Each New Index item opens a CREATE INDEX template in a new editor; the reference's New Index dialog is `could`. |
| Index | Script Index as ▸, ---, Rebuild, Reorganize, Disable, ---, Rename, Delete, ---, Refresh, Properties (read-only grid) |
| Statistics folder | New Statistics... (template), ---, Refresh |
| Statistics | Script Statistics as ▸, Delete, ---, Refresh, Properties (read-only grid) |

Rebuild / Reorganize / Disable show a confirmation listing the index and run
`ALTER INDEX … REBUILD | REORGANIZE | DISABLE` with progress in a small task dialog.

### 6.7 View node
New View... (template in editor) · Design † (hidden; View Designer is out of scope) ·
Select Top 1000 Rows · Edit Top 200 Rows · Script View as ▸ · View Dependencies · --- · Rename ·
Delete · --- · Refresh · Properties (read-only grid).

### 6.8 Stored procedure node
| # | Item | Behavior |
| --- | --- | --- |
| 1 | New Stored Procedure... | CREATE PROCEDURE template in a new editor. |
| 2 | **Modify** | New editor with the ALTER script (OE-006, ALTER To ▸ New Query Editor Window). |
| 3 | Execute Stored Procedure... | Dialog with a grid of parameters (Parameter, Data Type, Output Parameter, Pass Null Value check, Value); OK opens an editor with a generated `EXEC` batch and runs it. `should`. |
| 4 | Script Stored Procedure as ▸ | OE-006. |
| 5 | View Dependencies | 6.12. |
| --- | | |
| 6 | Rename | |
| 7 | Delete | DLG-011. |
| --- | | |
| 8 | Refresh | |
| 9 | Properties | Read-only grid + Permissions page (`could`). |

### 6.9 Function node
New ▸ (Inline Table-valued Function..., Multi-statement Table-valued Function..., Scalar-valued
Function... → templates) · **Modify** · Script Function as ▸ · View Dependencies · --- · Rename ·
Delete · --- · Refresh · Properties.

### 6.10 Security nodes
| Node | Items |
| --- | --- |
| Logins folder | New Login... (DLG-007), Filter ▸, ---, Refresh |
| Login | New Login..., Script Login as ▸, ---, Rename, Delete, ---, Refresh, **Properties** (DLG-007) |
| Server Roles folder | New Server Role... (template), ---, Refresh |
| Server role | Script Server Role as ▸, Delete (user-defined only), ---, Refresh, **Properties** (members list, read-only in phase 1) |
| Users folder | New User... (template in editor; dialog is `could`), Filter ▸, ---, Refresh |
| User | New User..., Script User as ▸, ---, Delete, ---, Refresh, **Properties** (read-only grid) |
| Database role | New Database Role..., Script Database Role as ▸, Delete, ---, Refresh, **Properties** |
| Schemas folder | New Schema... (template), Filter ▸, ---, Refresh |
| Schema | Script Schema as ▸, Delete, ---, Refresh, **Properties** |

### 6.11 Other nodes
| Node | Items |
| --- | --- |
| Any "list only" folder | Refresh |
| Any "list only" object | Script `<Type>` as ▸ (CREATE To, DROP To), ---, Refresh |
| Synonym | New Synonym..., Script Synonym as ▸, Delete, ---, Refresh, Properties |
| User-defined type / table type / sequence | New …, Script … as ▸, View Dependencies, Delete, ---, Refresh |
| Extended Events session | Start Session / Stop Session, Script Session as ▸, Delete, ---, Refresh (documented: Start, Delete, Script Session As) |
| Error Logs folder | Refresh |
| Error log entry | **View Log** (opens the log text read-only in a document tab with a filter box) |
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
Alt+Enter Properties †.

## 9. SQL it runs
| Action | Statement |
| --- | --- |
| Rename table/column/index/etc. | `EXEC sp_rename N'<schema>.<old>', N'<new>'[, N'COLUMN' | N'INDEX']` |
| Rename database | `ALTER DATABASE [<old>] MODIFY NAME = [<new>]` |
| Rename login | `ALTER LOGIN [<old>] WITH NAME = [<new>]` |
| Take offline / online | `ALTER DATABASE [<db>] SET OFFLINE [WITH ROLLBACK IMMEDIATE]` / `SET ONLINE` |
| Index maintenance | `ALTER INDEX [<ix>] ON [<s>].[<t>] REBUILD | REORGANIZE | DISABLE` |
| Trigger state | `ENABLE | DISABLE TRIGGER [<s>].[<tr>] ON [<s>].[<t>]` |
| XEvent session | `ALTER EVENT SESSION [<n>] ON SERVER STATE = START | STOP` |
| Dependencies (dependents) | `SELECT … FROM sys.dm_sql_referencing_entities(N'<s.o>', 'OBJECT')` recursively, joined to `sys.objects`; schema-bound flag from `sys.sql_expression_dependencies.is_schema_bound_reference` |
| Dependencies (dependencies) | `SELECT … FROM sys.sql_expression_dependencies WHERE referencing_id = OBJECT_ID(N'<s.o>')` recursively |
| Error log text | `EXEC sys.xp_readerrorlog <n>, 1` |

## 10. Linux adaptation
"Start PowerShell" and service control items do not exist. No replacement.

## 11. Acceptance criteria
- [ ] Right-clicking a table shows: New Table..., Design, Select Top 1000 Rows, Edit Top 200 Rows, Script Table as ▸, View Dependencies, ---, Rename, Delete, ---, Refresh, Properties.
- [ ] Right-clicking the Tables folder shows New ▸, Filter ▸, ---, Refresh; Filter ▸ shows Remove Filter (disabled without a filter) and Filter Settings.
- [ ] Right-clicking a user database shows New Database..., New Query, Script Database as ▸, Tasks ▸, Rename, Delete, Refresh, Properties in that order.
- [ ] Database ▸ Tasks shows Take Offline, Bring Online, ---, Shrink ▸, ---, Back Up..., Restore ▸, ---, Generate Scripts..., ---, Import Flat File..., Import Data..., Export Data... (phase 2 items disabled until implemented), and Generate Scripts... opens DLG-009 for that database.
- [ ] Right-clicking an Indexes folder shows New Index ▸, Rebuild All, Reorganize All, Disable All, ---, Filter ▸, ---, Refresh.
- [ ] System databases have no Rename or Delete.
- [ ] Double-clicking a stored procedure opens an editor containing its ALTER PROCEDURE script.
- [ ] Double-clicking a login opens its Properties dialog.
- [ ] Renaming a table with F2 runs `sp_rename` and the node shows the new name; a server error restores the old name and shows the message.
- [ ] Changing the option to 500 makes the table menu read "Select Top 500 Rows".
- [ ] View Dependencies lists dependents and switches to dependencies with the second radio button.
- [ ] No menu contains PowerShell, Policies, Facets or Azure items.

## 12. Dependencies
OE-001, OE-002, OE-005, OE-006, OE-007, DLG-003…DLG-009, DLG-011.

## 13. Sources
- https://learn.microsoft.com/ssms/object/manage-objects-by-using-object-explorer
- https://learn.microsoft.com/ssms/tutorials/scripting-ssms (screenshot `scripttable.png`: full table menu and Script submenu; Tasks items; XEvent session items)
- https://learn.microsoft.com/ssms/tutorials/ssms-tricks (screenshot `filter-settings.png`: Tables folder menu)
- https://learn.microsoft.com/ssms/object/object-dependencies
- https://learn.microsoft.com/ssms/object/delete-objects
- https://learn.microsoft.com/ssms/menu-help/options-sql-server-object-explorer-commands (rename prompt, Top n values)
- https://learn.microsoft.com/sql/relational-databases/import-export/import-flat-file-wizard (Tasks ▸ Import Flat File position)
- https://learn.microsoft.com/sql/integration-services/import-export-data/start-the-sql-server-import-and-export-wizard (Tasks ▸ Import Data / Export Data)
- Screenshots in `research/screenshots/`: `object-explorer.png` (database menu and Tasks), `11548_sql-server-management-studio-22-download-install-and-configure-16.webp` (Indexes menu).
