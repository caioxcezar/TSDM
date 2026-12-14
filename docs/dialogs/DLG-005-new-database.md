# DLG-005 New Database

## 1. ID & name
`DLG-005` New Database dialog

## 2. Purpose
Creates a database: name, owner, data and log files, filegroups, collation, recovery model and
options. Also defines two shared sub-dialogs: Change Autogrowth and the server folder picker.

## 3. Phase / Priority
Phase 1. Priority: must for General (name, owner, files) and Options (collation, recovery
model, compatibility); should for Filegroups, the options grid and Extended Properties.

## 4. Layout
Task dialog (DLG-002), title `New Database`. Pages captured in version 22.12 (D-NEWDB):
**General**, **Options**, **Filegroups** (no Extended Properties page; TSDM adds it as `could`).
Database name is empty and focused; the two file rows' logical names follow the typed name
(`` and `_log` while empty); Remove is disabled.

### General
```
| Database name: [                                   ]                                         |
| Owner:         [<default>                          ] [...]                                   |
| Database files:                                                                              |
| +--------------+-----------+----------------+-----------------+----------------------+---------------------+--------------+
| | Logical Name | File Type | Filegroup      | Initial Size(MB)| Autogrowth / Maxsize | Path                | File Name    |
| +--------------+-----------+----------------+-----------------+----------------------+---------------------+--------------+
| |              | Data      | PRIMARY        | 8               | By 64 MB, Unlimited  | /var/opt/mssql/data |              |
| | _log         | Log       | Not Applicable | 8               | By 64 MB, Unlimited  | /var/opt/mssql/data |              |
| +--------------+-----------+----------------+-----------------+----------------------+---------------------+--------------+
|                                                                       [ Add ]  [ Remove ]    |
```
Initial sizes are taken from the `model` database at open time (documented: "By default, this is
the value of the model database"); growth and maximum size are taken from `model` as well. The
`Use full-text indexing` check box (checked and disabled) appears under Owner (documented).

### Options, Filegroups, Extended Properties
Same layout as the corresponding pages of DLG-004 (Options header fields default to: Collation
`<default>`, Recovery model = model's, Compatibility level = server's highest, Containment type
`None`).

### Change Autogrowth sub-dialog (opened by the documented edit button of the Autogrowth cell; layout †)
```
+-- Change Autogrowth for <logical name> ---------------- [X] +
| [x] Enable Autogrowth                                       |
| File Growth                                                 |
|   ( ) In Percent     [10    ⇅]                              |
|   (•) In Megabytes   [64    ⇅]                              |
| Maximum File Size                                           |
|   ( ) Limited to (MB) [100   ⇅]                             |
|   (•) Unlimited                                             |
|                                         [ OK ] [ Cancel ]   |
+-------------------------------------------------------------+
```

### Server folder picker (Locate Folder) †
```
+-- Locate Folder - srv01 ------------------------------- [X] +
| Select the folder:                                          |
| ⊟ /                                                         |
|   ⊟ var                                                     |
|     ⊟ opt                                                   |
|       ⊟ mssql                                               |
|         ⊞ data                                              |
| Selected path: [/var/opt/mssql/data                       ] |
|                                         [ OK ] [ Cancel ]   |
+-------------------------------------------------------------+
```
For file selection (backup/restore) the same dialog adds a file list, a `Files of type` filter
(the caller's filters followed by `All Files (*)` †) and a `File name` box. The tree opens
expanded down to the row's current path (or the server default path when the cell does not hold
an absolute path); OK is enabled once the root has been listed. Cancel leaves the cell unchanged,
and the Path cell stays editable whether or not the picker was used.

## 5. Controls

| Control | Type | Label | Default | Enabled when | Behavior |
| --- | --- | --- | --- | --- | --- |
| Database name | text | `Database name:` | empty | always | Required; max 128 chars. Typing updates Logical Name of the first data file (`<name>`) and log file (`<name>_log`) until the user edits those cells manually. |
| Owner | text + `[...]` | `Owner:` | `<default>` (= current login) | always | Browse → Select Login. |
| Logical Name | grid text | | from name | always | Must be unique in the database. |
| File Type | grid drop-down | | `Data` / `Log` (`Filestream Data` deferred — FILESTREAM filegroup creation is not supported in New Database) | new rows only | First two rows fixed. |
| Filegroup | grid drop-down | | `PRIMARY` | data rows | Lists filegroups from the Filegroups page + `<new filegroup>`, which opens the New Filegroup dialog (documented): Name, Read-only, Default. |
| Initial Size (MB) | grid spin | | model's size | always | Min = model size for the primary file. |
| Autogrowth / Maxsize | read-only + `[...]` | | model's | always | Opens Change Autogrowth. Display format: `By 64 MB, Unlimited`, `By 10 percent, Limited to 2048 MB`, `None`. |
| Path | grid text + `[...]` | | server default data / log path | always | Server folder picker. |
| File Name | grid text | | empty = `<logical name>.mdf` / `.ndf` / `.ldf` | always | Shown in gray placeholder when empty. |
| Add | button | `Add` | | always | Appends a `Data` row with default values, file extension `.ndf`. |
| Remove | button | `Remove` | disabled | a user-added row is selected | The two initial rows cannot be removed. |

Options page controls: see DLG-004 §5 (`State ▸ Encryption Enabled` is read-only in New Database because enabling TDE requires creating a database encryption key first).

## 6. Menus & context menus
Script menu (DLG-002).

## 7. Behavior
1. Opens from Databases ▸ New Database... or any database ▸ New Database.... Requires CREATE
   DATABASE in master, or CREATE ANY DATABASE / ALTER ANY DATABASE (documented); without it OK
   fails with the server error.
2. The documented shortest path: type a name, press OK → database created with all defaults.
3. Validation on OK: name not empty; name not already used (server will also reject); logical
   names unique and non-empty; sizes > 0; paths non-empty. OK and Script validate filegroup
   names with SQL Server using the effective catalog collation. Non-contained databases use
   the selected collation or the instance default. Partially contained databases use SQL
   Server's fixed catalog collation. File assignments follow the selected filegroup row when
   the collation changes.
   When a different owner and read-only mode are selected, validation checks whether the
   connected login can still set read-only mode after transferring ownership. If it cannot,
   the dialog asks the user to change one of the selections before creating the database †.
4. `CREATE DATABASE` must run in autocommit mode (documented), so TSDM never wraps it in a
   transaction. OK runs `CREATE DATABASE` and then one `ALTER DATABASE … SET` per option that differs from
   what the new database inherited from model, then owner change and extended properties.
   If `CREATE DATABASE` succeeds and a later statement fails, the error box says the database
   was created but some options were not applied; the dialog closes and Object Explorer
   refreshes †.
5. On success the Databases folder refreshes and the new database node is selected.
6. Script produces the complete create script without executing.
7. The server folder picker lists folders with
   `sys.dm_os_enumerate_filesystem` (engine 14+) or `xp_dirtree` as fallback; if neither is
   permitted the picker shows "Cannot browse server folders" and the path must be typed.
   Folders are listed one level at a time when expanded (`WHERE level = 0` on the DMF, depth 1 on
   `xp_dirtree`; the DMF recurses otherwise). Names are compared with the server's syntax: case
   sensitive for `/` paths, case insensitive for drive and UNC paths. On Linux the server's `/`
   also lists the SQL Server platform layer's own entries (`binn`, `Windows`, …) because that is
   what the server sees.
8. Creating a database can take long with large initial sizes: Progress shows `Executing`,
   OK/Cancel are disabled, `Stop action now` cancels the statement.

## 8. Keyboard shortcuts
DLG-002; Alt+A Add, Alt+R Remove †.

## 9. SQL it runs
Read at open:
```sql
SELECT name, type_desc, size, growth, is_percent_growth, max_size FROM sys.master_files WHERE database_id = DB_ID('model');
SELECT SERVERPROPERTY('InstanceDefaultDataPath'), SERVERPROPERTY('InstanceDefaultLogPath');
SELECT recovery_model_desc, compatibility_level, collation_name FROM sys.databases WHERE name = 'model';
```
Create:
```sql
CREATE DATABASE [Sales]
 CONTAINMENT = NONE
 ON  PRIMARY
( NAME = N'Sales', FILENAME = N'/var/opt/mssql/data/Sales.mdf' , SIZE = 8192KB , MAXSIZE = UNLIMITED, FILEGROWTH = 65536KB )
 LOG ON
( NAME = N'Sales_log', FILENAME = N'/var/opt/mssql/data/Sales_log.ldf' , SIZE = 8192KB , MAXSIZE = 2048GB , FILEGROWTH = 65536KB )
 COLLATE Latin1_General_100_CI_AS;   -- only when a collation was chosen
GO
ALTER DATABASE [Sales] SET RECOVERY SIMPLE;
GO
ALTER AUTHORIZATION ON DATABASE::[Sales] TO [app_owner];
GO
```

## 10. Linux adaptation
- File paths belong to the server. The path separator used when composing `FILENAME` is taken
  from the default data path returned by the server (`/` or `\`).
- No local file dialog is ever used for server paths.

## 11. Acceptance criteria
- [ ] Databases ▸ New Database... opens `New Database` with pages General, Options, Filegroups, Extended Properties.
- [ ] The files grid starts with one `Data` row in PRIMARY and one `Log` row, with sizes, growth and paths from the server's defaults.
- [ ] Typing `Shop` in Database name fills logical names `Shop` and `Shop_log`.
- [ ] OK with only a name creates the database and it appears, selected, under Databases.
- [ ] OK with an empty name shows a validation message and executes nothing.
- [ ] An existing name produces the server's "already exists" error in the error box and the dialog stays open.
- [ ] Add appends a data file row; Remove deletes only user-added rows.
- [ ] The autogrowth `[...]` button opens Change Autogrowth and the cell text reflects the choice.
- [ ] Choosing a collation and recovery model on Options is reflected in the script (`COLLATE …`, `SET RECOVERY …`).
- [ ] Script ▸ New Query Window produces a runnable `CREATE DATABASE` script and creates nothing.
- [ ] The path `[...]` button browses folders on the server, not on the local machine.

## 12. Dependencies
DLG-002, DLG-004 (shared pages), OE-004.

## 13. Sources
- Reference capture (version 22.12, 2026-11-17): `docs/reference-captures/dialogs.md` D-NEWDB.
- https://learn.microsoft.com/sql/relational-databases/databases/create-a-database
- https://learn.microsoft.com/sql/relational-databases/databases/database-properties-files-page
- https://learn.microsoft.com/sql/relational-databases/databases/database-properties-filegroups-page
- https://learn.microsoft.com/sql/relational-databases/databases/database-properties-options-page
