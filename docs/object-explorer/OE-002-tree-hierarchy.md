# OE-002 Object Explorer tree hierarchy

## 1. ID & name
`OE-002` Object Explorer tree hierarchy

## 2. Purpose
Defines every node type in the tree, the order of nodes, their display text, and the catalog
query that populates each folder.

## 3. Phase / Priority
Phase 1. Priority: must for the server ▸ Databases ▸ database ▸ Tables/Views/Programmability/
Security branches and server ▸ Security ▸ Logins. Should for the remaining listed folders.
Folders marked `(P2)` appear only when the named phase 2 spec is implemented. Folders marked
`(list only)` show their children. Their actions are limited to Refresh and, for supported
object types, Script As (OE-004 §6.11). Backup devices, linked servers and server DDL triggers
offer Refresh only until scripting support is added for those object types.

## 4. Layout
The source shows the top of this hierarchy in screenshots (server node; Databases with System
Databases, Database Snapshots and user databases; under a database: Database Diagrams, Tables,
Views, External Resources, Synonyms, Programmability, Service Broker, Storage, Security; under
the server: Security, Server Objects, Replication, PolyBase, Always On High Availability,
Management, Integration Services Catalogs, SQL Server Agent, XEvent Profiler). Version 22
screenshots (`research/screenshots/ssms.png`, `object-explorer.png`, `11548_…-16.webp`) confirm
the same top levels, add a **Query Store** folder after Programmability, show the Tables
subfolders System Tables, FileTables, External Tables, Graph Tables, and the table children
Columns, Keys, Constraints, Triggers, Indexes, Statistics. Node text formats and the levels below were captured from version 22.12 (OE-TREE-TABLE-EXPANDED, OE-TREE-ORDER-EXPANDED, OE-TREE-SERVER-EXPANDED, C-PROC). Children of Tables, in order: System Tables, FileTables, External Tables, Graph Tables, user tables, Dropped Ledger Tables; children of Views: System Views, user views, Dropped Ledger Views. A few deeper folders (database state suffixes, return value of a function) remain `UNSPECIFIED (OQ-010)`.

```
🖥 <server> (SQL Server <version> - <login>)
├─ 📁 Databases
│  ├─ 📁 System Databases
│  │  ├─ 🛢 master   ├─ 🛢 model   ├─ 🛢 msdb   └─ 🛢 tempdb
│  ├─ 📁 Database Snapshots
│  └─ 🛢 <database>                         (one per user database, A–Z)
│     ├─ 📁 Tables
│     │  ├─ 📁 System Tables
│     │  ├─ 📁 FileTables                   (list only)
│     │  ├─ 📁 External Tables              (list only)
│     │  ├─ 📁 Graph Tables                 (list only)
│     │  └─ ▦ <schema>.<table>
│     │     ├─ 📁 Columns
│     │     │  └─ ▯ <name> (<PK|FK, >type, null|not null)
│     │     ├─ 📁 Keys           └─ 🔑 <key name>
│     │     ├─ 📁 Constraints    └─ ☑ <check or default name>
│     │     ├─ 📁 Triggers       └─ ⚡ <trigger name>
│     │     ├─ 📁 Indexes        └─ ⌗ <index name> (Clustered|Non-Clustered, Unique|Non-Unique …)
│     │     └─ 📁 Statistics     └─ ∑ <statistics name>
│     ├─ 📁 Views
│     │  ├─ 📁 System Views
│     │  └─ ▤ <schema>.<view>
│     │     ├─ 📁 Columns   ├─ 📁 Triggers   ├─ 📁 Indexes   └─ 📁 Statistics
│     ├─ 📁 Synonyms          └─ ↪ <schema>.<synonym>
│     ├─ 📁 Programmability
│     │  ├─ 📁 Stored Procedures
│     │  │  ├─ 📁 System Stored Procedures
│     │  │  └─ ƒ <schema>.<procedure>
│     │  │     └─ 📁 Parameters  └─ @ <@name> (type, Input|Output, default|No default)
│     │  ├─ 📁 Functions
│     │  │  ├─ 📁 Table-valued Functions   └─ ƒ <schema>.<function> ▸ 📁 Parameters
│     │  │  ├─ 📁 Scalar-valued Functions  └─ ƒ <schema>.<function> ▸ 📁 Parameters
│     │  │  ├─ 📁 Aggregate Functions                       (list only)
│     │  │  └─ 📁 System Functions                          (should; static list by category)
│     │  ├─ 📁 Database Triggers   └─ ⚡ <trigger name>
│     │  ├─ 📁 Types
│     │  │  ├─ 📁 System Data Types                         (static list by category)
│     │  │  ├─ 📁 User-Defined Data Types   └─ <schema>.<type>
│     │  │  └─ 📁 User-Defined Table Types  └─ <schema>.<type>
│     │  └─ 📁 Sequences           └─ <schema>.<sequence>
│     ├─ 📁 Query Store                                       (P2-015)
│     ├─ 📁 Storage                                           (list only)
│     │  ├─ 📁 Filegroups  ├─ 📁 Partition Schemes  └─ 📁 Partition Functions
│     └─ 📁 Security
│        ├─ 📁 Users              └─ 👤 <user>
│        ├─ 📁 Roles
│        │  ├─ 📁 Database Roles  └─ 👥 <role>
│        │  └─ 📁 Application Roles
│        └─ 📁 Schemas            └─ ◫ <schema>
├─ 📁 Security
│  ├─ 📁 Logins                   └─ 👤 <login>
│  ├─ 📁 Server Roles             └─ 👥 <role>
│  └─ 📁 Credentials                                          (list only)
├─ 📁 Server Objects
│  ├─ 📁 Backup Devices                                       (list only)
│  ├─ 📁 Linked Servers           └─ 🔗 <linked server>       (list only)
│  └─ 📁 Triggers                                             (server DDL triggers, list only)
├─ 📁 Management
│  ├─ 📁 Extended Events ▸ 📁 Sessions ▸ ● <session>          (list only; start/stop in P2-014)
│  └─ 📁 Error Logs ▸ 📄 Current / Archive #n                 (should; read-only viewer in O-23)
├─ ⏱ SQL Server Agent                                         (P2-013)
└─ 📁 XEvent Profiler                                         (P2-014)
```

Not shown at all (see out-of-scope.md): Database Diagrams, External Resources, Service Broker,
Replication, PolyBase, Always On High Availability, Integration Services Catalogs, Policy
Management, Data Collection, Resource Governor, Maintenance Plans, Query Store (until P2-015
adds a `Query Store` folder under each database), Full Text Catalogs, Assemblies, Rules,
Defaults, Plan Guides, Audits, Cryptographic Providers, Endpoints.

"SQL Server Agent" keeps its engine name because it is the name of the engine's job service, in
the same way as "SQL Server Authentication".

## 5. Controls
The tree is one control. Node display text rules:

| Node | Text | Example |
| --- | --- | --- |
| Server | `<typed name> (SQL Server <major.minor.build> - <login>)` | `srv01 (SQL Server 16.0.4135 - sa)` |
| Database | `<name>`, plus a state suffix in parentheses when not ONLINE or when restricted: `(Restoring...)`, `(Recovery Pending)`, `(Offline)`, `(Read-Only)`, `(Single User)`, `(Emergency)`, `(Suspect)` † | `Archive (Read-Only)` |
| Schema-scoped object | `<schema>.<name>` | `Sales.Customer` |
| Column | `<name> (<flags>, <type>, <null|not null>)` where flags = `PK`, `FK`, comma-separated, omitted when none; type as in DDL with length/precision and no space after the comma (`nvarchar(100)`, `decimal(9,4)`, `nvarchar(max)`, `varbinary(max)`, `datetime2(7)`, `char(1)`); typed XML shows `XML(.)` | `CustomerId (PK, int, not null)`, `CustomerId (FK, int, not null)` |
| Key | constraint name | `PK_Customer` |
| Index | `<name> (<properties>)`: a clustered primary key shows `(Clustered)`; other indexes show `(Unique, Non-Clustered)` or `(Non-Unique, Non-Clustered)` | `PK_Customer (Clustered)`, `IX_Order_CustomerId (Non-Unique, Non-Clustered)` |
| Parameter | `<@name> (<type>, <Input|Input/Output>, <No default|Default>)`, in declaration order | `@From (datetime, Input, Default)`, `@Count (int, Input/Output, No default)` |
| Return value | Procedures: last child of Parameters, `Returns integer`. Functions: `Returns <type>` as a child of Parameters † (not captured) | `Returns integer` |
| Empty folder | expands to nothing; the expander disappears after the first load (observed on Triggers) | |
| Loading folder | `<folder name> (expanding...)` while its children load | `Tables (expanding...)` |
| Constraint, trigger, statistic, user, login, job | bare name | `CK_Customer_Balance`, `TR_Order_Insert` |
| Filtered folder | `<folder name> (filtered)` (OE-005) | `Tables (filtered)` |

Sort order: folders first in the fixed order shown above, then objects sorted by display text
using case-insensitive ordinal comparison †.

## 6. Menus & context menus
OE-004.

## 7. Behavior

Stop invalidates outstanding loads for the affected node. Refresh supersedes the previous load. Discard late children, errors and status from either load. A node with no completed load keeps its expand arrow until a current request finishes, including after Stop or a failed first attempt.
1. Every folder loads lazily (OE-001 §7).
2. **System object placement.** Objects with `is_ms_shipped = 1` go into the "System …"
   subfolder of their type. The four system databases go under System Databases. When "Hide
   system objects" is on, those subfolders are omitted.
3. **Permissions.** Objects the login cannot see are simply absent. A database the login cannot
   access is listed but expanding it shows the error
   "The database `<name>` is not accessible." and the node stays collapsed.
4. **Engine version.** The minimum supported engine is SQL Server 2017 (14.x) (decision of
   16 Nov 2026). Connecting to an older engine succeeds, but a yellow banner at the top of
   Object Explorer says "This server version is older than the minimum supported (14.0); some
   features may not work." and nothing else is adapted. Every folder listed above exists on
   14.x, so no folder is hidden by version. Features newer than 14.x are detected per server:
   the Query Store folder is shown only when `sys.database_query_store_options` reports the store
   is not OFF; ledger, vector and JSON index items appear only when the catalog columns exist.
5. **Group by schema** (toggle, OE-001 control 7). When on, Tables, Views, Synonyms, Stored
   Procedures and Functions folders show one subfolder per schema that has objects; object text
   drops the schema prefix. Default off; default configurable in DLG-010 (Object Explorer ▸
   General), as documented in the 22.4 release notes.
   - Schema subfolders show the bare schema name with the plain folder icon. They come after the
     fixed folders of their parent (System Tables, FileTables, …), sorted A–Z by the §5 comparer.
     Objects inside them keep the §5 order †.
   - The grouped folders are Tables, Views, Synonyms, Stored Procedures, and the Table-valued,
     Scalar-valued and Aggregate Functions subfolders of Functions. System and special subfolders
     (System Tables, FileTables, External Tables, Graph Tables, System Views, System Stored
     Procedures) keep their flat `<schema>.<name>` lists †.
   - The toggle covers every connected server. Changing it reloads each loaded grouped folder:
     expanded folders reload in place and collapsed ones reload on the next expand. The toggle is
     session state. The DLG-010 option sets its value at startup, and saving the option resets
     the toggle to match it †.
   - A schema subfolder's context menu has only Refresh, which reloads the folder it belongs to †.
   - The per-folder child cap (OE-001 §7) counts grouped objects, not schema subfolders.
6. **Static folders.** System Data Types and System Functions are built from a list shipped with
   TSDM (`ObjectExplorerSystemCatalog`), filtered by engine version: an entry newer than the
   connected engine is omitted (for example `json` and `vector` need 17.x, `GREATEST` and
   `GENERATE_SERIES` need 16.x), and an unknown version uses the 14.x list. A category with no
   entries for the engine is omitted.
   - System Data Types categories, in order: Exact Numerics, Approximate Numerics, Date and Time,
     Character Strings, Unicode Character Strings, Binary Strings, Other Data Types, Spatial †.
     Entries are the built-in `sys.types` names (`bigint`, `nvarchar`, `geography`, …).
   - System Functions categories, in order: Aggregate Functions, Configuration Functions, Cursor
     Functions, Date and Time Functions, Logical Functions, Mathematical Functions, Metadata
     Functions, Other Functions, Rowset Functions, Security Functions, String Functions, System
     Statistical Functions, Text and Image Functions †. Entries are upper-case T-SQL names without
     parentheses (`ABS`, `@@SPID`) †.
   - Entries inside a category are sorted with the §5 comparer and have no children. Category
     folders and entries offer Refresh only (OE-004 §6.11); they cannot be scripted or deleted.
7. **Stale nodes.** If an action targets an object that no longer exists, show the server error
   and offer to refresh the parent folder.

## 8. Keyboard shortcuts
See OE-001.

## 9. SQL it runs
The reference does not publish its catalog queries (it only says the tree queries the server on
first expansion). The following are TSDM's design, written for the minimum engine (14.x) and
verified by the integration tests of each folder issue. All run on a pooled connection of the
server node; database-scoped ones run after `USE [<db>]` or with three-part
names. Filters (OE-005) add predicates to the `WHERE` clause.

| Folder | Query shape |
| --- | --- |
| Databases | `SELECT name, database_id, state_desc, is_read_only, user_access_desc, source_database_id FROM sys.databases` — `database_id <= 4` → System Databases; `source_database_id IS NOT NULL` → Database Snapshots; rest are user databases. |
| Tables | `SELECT s.name, t.name, t.object_id, t.is_ms_shipped, t.create_date, t.temporal_type, t.is_external, t.is_node, t.is_edge, t.is_filetable FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id` (all columns exist on 14.x) |
| Columns | `SELECT c.name, c.column_id, TYPE_NAME(c.user_type_id), c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed FROM sys.columns c WHERE c.object_id = @id ORDER BY c.column_id` plus PK membership from `sys.index_columns`/`sys.indexes (is_primary_key = 1)` and FK membership from `sys.foreign_key_columns`. Columns are shown in `column_id` order, not alphabetically. |
| Keys | `sys.key_constraints` (PK, UQ) and `sys.foreign_keys` where `parent_object_id = @id` |
| Constraints | `sys.check_constraints` and `sys.default_constraints` where `parent_object_id = @id` |
| Triggers (table/view) | `sys.triggers WHERE parent_id = @id` |
| Indexes | `sys.indexes WHERE object_id = @id AND index_id > 0 AND is_hypothetical = 0` |
| Statistics | `sys.stats WHERE object_id = @id` |
| Views | `sys.views` joined to `sys.schemas` (`is_ms_shipped = 0`) for user views; `sys.all_views` joined to `sys.schemas` (`is_ms_shipped = 1`) for System Views |
| Synonyms | `sys.synonyms` |
| Stored Procedures | `sys.procedures` |
| Functions | `sys.objects WHERE type IN ('FN','IF','TF','FS','FT','AF')`; `IF`,`TF`,`FT` → table-valued; `FN`,`FS` → scalar; `AF` → aggregate |
| Parameters | `sys.parameters WHERE object_id = @id ORDER BY parameter_id` |
| Database Triggers | `sys.triggers WHERE parent_class = 0` |
| User-Defined Data Types | `sys.types WHERE is_user_defined = 1 AND is_table_type = 0` |
| User-Defined Table Types | `sys.table_types` |
| Sequences | `sys.sequences` |
| Filegroups / Partition Schemes / Partition Functions | `sys.filegroups` / `sys.partition_schemes` / `sys.partition_functions` |
| Users | `sys.database_principals WHERE type IN ('S','U','G','E','X','C','K')` |
| Database Roles / Application Roles | `sys.database_principals WHERE type = 'R'` / `type = 'A'` |
| Schemas | `sys.schemas` |
| Logins | `sys.server_principals WHERE type IN ('S','U','G','E','X','C','K')` |
| Server Roles | `sys.server_principals WHERE type = 'R'` |
| Credentials | `sys.credentials` |
| Backup Devices | `sys.backup_devices` |
| Linked Servers | `sys.servers WHERE is_linked = 1` |
| Server Triggers | `sys.server_triggers` |
| Extended Events Sessions | `sys.server_event_sessions` left-joined to `sys.dm_xe_sessions` for running state when the login has permission to read the DMV. With catalog access alone, list the visible sessions without a state badge. |
| Error Logs | `EXEC master.sys.xp_enumerrorlogs`; show the current log first and then archives 1–99 in numeric order, limited to the numbers `xp_readerrorlog` accepts. |

## 10. Linux adaptation
None beyond OE-001 §10.

## 11. Acceptance criteria
- [ ] Refresh during a delayed first load. Deliver the old children and completion after Refresh. Only the refreshed children appear, and only a successful empty load removes the arrow.
- [ ] A connected server shows Databases, Security, Server Objects, Management in that order (phase 2 nodes after them when implemented).
- [ ] Databases shows System Databases and Database Snapshots folders first, then user databases A–Z.
- [ ] A user database shows Tables, Views, Synonyms, Programmability, Storage, Security in that order.
- [ ] A table node shows Columns, Keys, Constraints, Triggers, Indexes, Statistics in that order.
- [ ] A primary key int column shows as `<name> (PK, int, not null)`; an `nvarchar(50)` nullable column as `<name> (nvarchar(50), null)`.
- [ ] Columns are listed in ordinal order.
- [ ] System tables appear only under System Tables.
- [ ] An offline database shows `(Offline)` after its name and cannot be expanded.
- [ ] A read-only database shows `(Read-Only)`.
- [ ] Folders for out-of-scope features are absent.
- [ ] Tables shows System Tables, FileTables, External Tables, Graph Tables before the user tables.
- [ ] Connecting to a 13.x engine shows the minimum-version banner.
- [ ] A procedure's Parameters folder lists each parameter with type and direction.
- [ ] With Group by Schema on, Tables shows one folder per schema and table names without the schema prefix.

## 12. Dependencies
OE-001, OE-003, OE-005.

## 13. Sources
- Reference captures (version 22.12): `docs/reference-captures/context-menus.md` OE-TREE-TABLE-EXPANDED, OE-TREE-ORDER-EXPANDED, OE-TREE-SERVER-EXPANDED, C-DATABASE (database children), C-PROC (parameter nodes), C-TABLES (Tables children), C-USERS, C-LOGINS.
- https://learn.microsoft.com/ssms/object/object-explorer
- https://learn.microsoft.com/ssms/object/manage-objects-by-using-object-explorer
- https://learn.microsoft.com/ssms/object/hide-system-objects-in-object-explorer
- https://learn.microsoft.com/ssms/sql-server-management-studio-ssms (screenshot `ssms.png`: server and database level folders)
- https://learn.microsoft.com/ssms/tutorials/ssms-configuration (screenshots `objectexplorer.png`, `toolbar.png`: server-level folders)
- https://learn.microsoft.com/ssms/tutorials/scripting-ssms (table children, Programmability ▸ Stored Procedures, Management ▸ Extended Events ▸ Sessions)
- https://learn.microsoft.com/ssms/tutorials/ssms-tricks (Tables ▸ System Tables, FileTables, External Tables)
- https://learn.microsoft.com/ssms/release-notes-22 (group by schema)
- Screenshots in `research/screenshots/`: `ssms.png`, `object-explorer.png`, `11548_sql-server-management-studio-22-download-install-and-configure-16.webp`, `color-theme-options.png`.
