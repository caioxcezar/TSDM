# DLG-004 Database Properties

## 1. ID & name
`DLG-004` Database Properties dialog

## 2. Purpose
Shows and edits the properties of one database: summary, files, filegroups, options, change
tracking, permissions, extended properties.

## 3. Phase / Priority
Phase 1. Priority: must for General, Files, Options. Should for Filegroups and Extended
Properties. Could for Change Tracking, Permissions, Query Store (the last with P2-015).

## 4. Layout
Task dialog (DLG-002), title `Database Properties - <name>`. Pages in order: **General**,
**Files**, **Filegroups**, **Options**, **Change Tracking**, **Permissions**, **Extended
Properties**, **Query Store** (P2-015). Mirroring and Transaction Log Shipping pages are out of
scope.

### General (read-only property grid)
| Category | Rows (documented names) |
| --- | --- |
| Backup | Last Database Backup; Last Database Log Backup |
| Database | Name; Status; Owner; Date Created; Size; Space Available; Number of Users |
| Maintenance | Collation Name |

Size and Space Available are in megabytes (documented), shown as `512.00 MB`; backup dates show
`None` when never backed up (captured). Owner is changed on the Files page and collation on the Options
page (documented).

### Files
```
| Database name: [Sales                         ]  (read-only)                         |
| Owner:         [sa                            ] [...]                                |
| Database files:                                                                      |
| +-------------+-----------+-----------+----------+---------------------+------------+----------+
| | Logical Name| File Type | Filegroup | Size (MB)| Autogrowth / Maxsize| Path       | File Name|
| +-------------+-----------+-----------+----------+---------------------+------------+----------+
| | Sales       | Data      | PRIMARY   | 512      | By 64 MB, Unlimited | /var/opt/..| Sales.mdf|
| | Sales_log   | Log       | Not Appl..| 64       | By 64 MB, Limited ..| /var/opt/..| Sales_log.ldf|
| +-------------+-----------+-----------+----------+---------------------+------------+----------+
|                                                              [ Add ]  [ Remove ]     |
```
Documented columns: Logical Name, File Type, Filegroup, Initial Size, Autogrowth, Path, File
Name; buttons Add, Remove; fields Database name, Owner, and a **Use full-text indexing** check box
that is always checked and disabled (documented).

### Filegroups
```
| Rows                                                                |
| +-----------+-------+-----------+---------+------------------------+|
| | Name      | Files | Read-Only | Default | Autogrow All Files     ||
| | PRIMARY   | 1     | [ ]       | [x]     | [ ]                    ||
| +-----------+-------+-----------+---------+------------------------+|
|                                         [ Add Filegroup ] [ Remove ]|
```
FILESTREAM and memory-optimized filegroup sections are shown read-only when such filegroups
exist, otherwise hidden.

### Options
Header fields, then a property grid:
```
| Collation:           [SQL_Latin1_General_CP1_CI_AS           ▾]    |
| Recovery model:      [Full                                   ▾]    |
| Compatibility level: [SQL Server 2022 (160)                  ▾]    |
| Containment type:    [None                                   ▾]    |
| Other options:                                                     |
| ⊟ Automatic ... (property grid, categories below)                  |
```

| Category | Rows (documented) |
| --- | --- |
| Automatic | Auto Close; Auto Create Incremental Statistics; Auto Create Statistics; Auto Shrink; Auto Update Statistics; Auto Update Statistics Asynchronously |
| Containment (enabled only when containment ≠ None) | Default Fulltext Language LCID; Default Language; Nested Triggers Enabled; Transform Noise Words; Two Digit Year Cutoff |
| Cursor | Close Cursor on Commit Enabled; Default Cursor (True = LOCAL, False = GLOBAL; documented) |
| Database Scoped Configurations | Legacy Cardinality Estimation; … for Secondary; Max DOP; Max DOP for Secondary; Parameter Sniffing; … for Secondary; Query Optimizer Fixes; … for Secondary |
| FILESTREAM | FILESTREAM Directory Name; FILESTREAM Non-transacted Access (OFF / READ_ONLY / FULL) — shown only when FILESTREAM is enabled on the server |
| Miscellaneous | Allow Snapshot Isolation; ANSI NULL Default; ANSI NULLS Enabled; ANSI Padding Enabled; ANSI Warnings Enabled; Arithmetic Abort Enabled; Concatenate Null Yields Null; Cross-database Ownership Chaining Enabled (read-only); Date Correlation Optimization Enabled; Delayed Durability; Is Read Committed Snapshot On; Numeric Round-Abort; Parameterization (Simple/Forced); Quoted Identifiers Enabled; Recursive Triggers Enabled; Trustworthy (read-only); VarDecimal Storage Format Enabled (read-only) |
| Recovery | Page Verify (None / TornPageDetection / Checksum); Target Recovery Time (Seconds) |
| Service Broker | Broker Enabled; Honor Broker Priority; Service Broker Identifier (read-only) |
| State | Database Read Only; Database State (read-only); Encryption Enabled; Restrict Access (Multiple / Single / Restricted) |

Enabling Auto Create Incremental Statistics also enables Auto Create Statistics. Turning off
Auto Create Statistics clears Auto Create Incremental Statistics. OK and Script emit one
`AUTO_CREATE_STATISTICS` statement for a change to either setting.

The Azure category of the reference is omitted.

### Change Tracking (could)
Property grid (documented): Change Tracking (True/False), Retention Period (default 2), Retention
Period Units (Days default / Hours / Minutes; minimum 1 minute), Auto Clean-Up (True/False;
turning it on resets a custom retention to 2 days).

### Extended Properties
```
| Database:  Sales                Collation: SQL_Latin1_General_CP1_CI_AS |
| Properties:                                                             |
| +----------------------+----------------------------------------------+ |
| | Name                 | Value                                        | |
| | MS_Description       | Sales OLTP database                          | |
| | *                    |                                              | |
| +----------------------+----------------------------------------------+ |
|                                                              [ Delete ] |
```

### Permissions (could)
As DLG-007 Securables, scoped to the database: upper grid of users/roles with Search..., lower
grid of permissions with Grant / With Grant / Deny check boxes. With Grant reflects the
explicit grant option. Effective permissions are read-only and use the selected principal's
execution context on the server. When the principal cannot be impersonated, the page displays
that the effective list is unavailable.

### Query Store (could; P2-015)
Property grid (captured rows and defaults: `Operation Mode (Actual)` Read write, `Data Flush Interval (Minutes)` 15,
`Statistics Collection Interval` 1 Hour, `Max Plans Per Query` 200, `Max Size (MB)` 1000, `Query Store Capture Mode`
Auto), then `Current Disk Usage` with two pie charts and `Purge Query Data` (captured). † TSDM's rows by category:

| Category | Rows |
| --- | --- |
| General | Operation Mode (Actual) (read-only: Off, Read only, Read write, Error); Operation Mode (Requested) (Off / Read only / Read write) |
| Monitoring | Data Flush Interval (Minutes); Statistics Collection Interval (1, 5, 10, 15, 30 Minutes, 1 Hour, 1 Day) |
| Query Store Retention | Max Plans Per Query; Max Size (MB); Query Store Capture Mode (All / Auto / None; a Custom capture policy is shown read-only); Size Based Cleanup Mode (Off / Auto); Stale Query Threshold (Days) |
| Wait Statistics Capture | Wait Statistics Capture Mode (On / Off) |

† While the requested mode is Off only that row is editable. Numbers are whole numbers from 1 (Data Flush Interval
up to 35791394 minutes, the others up to 2147483647); others fail validation like the Options page. master and
tempdb, which cannot use Query Store, show every row read-only. The pies show Query Store against the rest of the
database (caption `Database Size: <n> MB`, legend `Query Store` / `Other Data`) and the used part of the maximum
size (caption `Query Store Size: <n> MB`, legend `Used` / `Available`), each legend row as `<slice>: <n> MB` with
a swatch in the slice color. `Purge Query Data` is enabled while Query Store is on;
after a Yes / No confirmation (`Do you want to delete all Query Store data of database <name>? This cannot be
undone.`) it runs `SET QUERY_STORE CLEAR` at once, then refreshes the usage and keeps the page's other edits for OK.

## 5. Controls

| Control | Type | Notes |
| --- | --- | --- |
| Owner + `[...]` | text + browse | Browse opens Select Login (list of logins with a filter box). |
| Files grid — Logical Name | editable text | Rename via `MODIFY FILE (NAME, NEWNAME)`. |
| Files grid — File Type | read-only for existing; drop-down for new rows | Documented values: `Data`, `Log`, `Filestream Data` (Filestream Data adds a container to the memory-optimized filegroup). |
| Files grid — Filegroup | drop-down of row filegroups + `<new filegroup>` for new data files; `Not Applicable` for log | `<new filegroup>` opens the New Filegroup dialog (documented). Default `PRIMARY`. |
| Files grid — Size (MB) | spin | Can only grow here; smaller than current → "use Shrink" message †. |
| Files grid — Autogrowth / Maxsize | read-only text + `[...]` | Opens Change Autogrowth (DLG-005 §4). |
| Files grid — Path, File Name | read-only for existing (documented: the path of an existing file cannot be changed); editable for new rows (`[...]` server folder picker) | For FILESTREAM containers the path is a folder and File Name is blank. |
| Add / Remove | buttons | Remove disabled for the primary data file and the primary log file (documented); a file can be removed only when empty (documented), otherwise OK fails with the server error. |
| Collation | drop-down | All collations from `fn_helpcollations()`; type-ahead. |
| Recovery model | drop-down | Full, Bulk-Logged, Simple (documented). |
| Compatibility level | drop-down | Levels the server supports, labeled `<product version name> (<level>)`. |
| Containment type | drop-down | None, Partial (if the server allows contained databases). |
| Property grid rows | True/False or enumerated drop-downs, spin for numbers | Read-only rows gray. |

## 6. Menus & context menus
Script menu (DLG-002); property grid menu (SH-008); Files grid has no context menu.

## 7. Behavior
1. Loads General first; other pages on first visit.
2. OK generates only statements for changed values, in this order: owner change, file/filegroup
   adds and modifications, removes, `ALTER DATABASE … SET` options, collation, scoped
   configurations, extended properties, Query Store options.
3. Options that need exclusive access (collation, read-only, single-user, RCSI): on failure
   because of other connections, the error box explains and offers no automatic kill †.
4. Changing collation shows a warning that it requires exclusive access and affects only new
   objects.
5. Setting Restrict Access to SINGLE_USER warns that other connections are closed
   (`WITH ROLLBACK IMMEDIATE` is used) †.
6. Offline or inaccessible database: only General loads, with Status shown; other pages show
   "Not available while the database is offline."
7. System databases: Files/Options editable within engine rules; rename/owner disabled for
   master, model, tempdb.

## 8. Keyboard shortcuts
DLG-002. In grids: F2 edit cell, Tab next cell, Del on a new (unsaved) row removes it.

## 9. SQL it runs
Read: `sys.databases` (all option columns), `sys.database_files`, `sys.filegroups`,
`sys.master_files`, `FILEPROPERTY(name,'SpaceUsed')`, `msdb.dbo.backupset` (last full `D` and log
`L` backup dates), `sys.dm_exec_sessions` (user count), `sys.database_scoped_configurations`,
`sys.change_tracking_databases`, `sys.extended_properties WHERE class = 0`,
`sys.fn_helpcollations()`, `sys.database_query_store_options`.

Write (examples):
```sql
ALTER AUTHORIZATION ON DATABASE::[Sales] TO [app_owner];
ALTER DATABASE [Sales] ADD FILEGROUP [ARCHIVE];
ALTER DATABASE [Sales] ADD FILE ( NAME = N'Sales2', FILENAME = N'/var/opt/mssql/data/Sales2.ndf',
    SIZE = 8192KB, FILEGROWTH = 65536KB ) TO FILEGROUP [ARCHIVE];
ALTER DATABASE [Sales] MODIFY FILE ( NAME = N'Sales', SIZE = 1048576KB );
ALTER DATABASE [Sales] SET RECOVERY SIMPLE WITH NO_WAIT;
ALTER DATABASE [Sales] SET AUTO_SHRINK OFF WITH NO_WAIT;
ALTER DATABASE [Sales] SET COMPATIBILITY_LEVEL = 160;
ALTER DATABASE [Sales] COLLATE Latin1_General_100_CI_AS;
USE [Sales]; ALTER DATABASE SCOPED CONFIGURATION SET MAXDOP = 4;
USE [Sales]; EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'…';
ALTER DATABASE [Sales] SET QUERY_STORE = ON;   -- only when turning it on, then the changed options:
ALTER DATABASE [Sales] SET QUERY_STORE (OPERATION_MODE = READ_WRITE, MAX_STORAGE_SIZE_MB = 2048,
    CLEANUP_POLICY = (STALE_QUERY_THRESHOLD_DAYS = 60));
ALTER DATABASE [Sales] SET QUERY_STORE = OFF;
ALTER DATABASE [Sales] SET QUERY_STORE CLEAR;  -- Purge Query Data, run at once
```

## 10. Linux adaptation
Paths are server paths (see DLG-003 §10). Dates in General use the client locale.

## 11. Acceptance criteria
- [ ] Database ▸ Properties opens `Database Properties - <name>` on General with the documented rows, all read-only.
- [ ] Files lists each file with logical name, type, filegroup, size, autogrowth, path and file name.
- [ ] Adding a data file and pressing Script yields an `ALTER DATABASE … ADD FILE` statement; OK creates the file.
- [ ] The primary data file cannot be removed.
- [ ] Options shows Collation, Recovery model, Compatibility level, Containment type above a categorized grid with the categories Automatic, Containment, Cursor, Database Scoped Configurations, Miscellaneous, Recovery, Service Broker, State.
- [ ] Changing Recovery model to Simple and pressing OK runs `ALTER DATABASE … SET RECOVERY SIMPLE`; reopening shows Simple.
- [ ] Only changed options are scripted.
- [ ] Adding an extended property persists it and it appears on reopen.
- [ ] An offline database shows only the General page content.
- [ ] No mirroring, log shipping or Azure pages are present.

## 12. Dependencies
DLG-002, SH-008, DLG-005 (autogrowth dialog, server folder picker), OE-004.

## 13. Sources
- Reference captures (version 22.12, 2026-11-17): `docs/reference-captures/dialogs.md` D-DBPROPS (pages General, Files, Filegroups, Options, Configurations, Change Tracking, Permissions, Extended Properties, Query Store; Transaction Log Shipping out of scope).
- https://learn.microsoft.com/sql/relational-databases/databases/database-properties-general-page
- https://learn.microsoft.com/sql/relational-databases/databases/database-properties-files-page
- https://learn.microsoft.com/sql/relational-databases/databases/database-properties-filegroups-page
- https://learn.microsoft.com/sql/relational-databases/databases/database-properties-options-page
- https://learn.microsoft.com/sql/relational-databases/databases/database-properties-changetracking-page
- https://learn.microsoft.com/sql/relational-databases/databases/database-properties-query-store-page
- https://learn.microsoft.com/ssms/property-pages-in-sql-server-management-studio
- https://learn.microsoft.com/sql/relational-databases/databases/create-a-database
