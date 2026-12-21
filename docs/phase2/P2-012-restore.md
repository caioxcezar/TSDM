# P2-012 Restore Database

## 1. ID & name
`P2-012` Restore Database dialog

## 2. Purpose
Restores a database from backup history or from backup files on the server, building a restore
plan (full + differential + logs) and optionally relocating files.

## 3. Phase / Priority
Phase 2. Priority: should (restore from device, full/differential); could (history-based plans,
point-in-time timeline, tail-log backup).

## 4. Layout
Task dialog (DLG-002), title `Restore Database - <database>`. Pages (documented): **General**,
**Files**, **Options**. A banner line under the toolbar shows plan validation messages.

```
General
| Source                                                                         |
|   (•) Database: [Sales                              ▾]                         |
|   ( ) Device:   [/var/opt/mssql/data/Sales.bak       ] [...]                   |
|        Database: [Sales                             ▾]                         |
| Destination                                                                    |
|   Database:   [Sales_copy                           ▾]                         |
|   Restore to: [The last backup taken (15/11/2026 02:00:04)]  [ Timeline... ]   |
| Restore plan                                                                   |
|   Backup sets to restore:                                                      |
|   +---------+----------------------+-----------+--------------+--------+-----+ |
|   | Restore | Name                 | Component | Type         | Server | ... | |
|   | [x]     | Sales-Full Database..| Database  | Full         | srv01  |     | |
|   | [x]     | Sales-Diff ...       | Database  | Differential | srv01  |     | |
|   +---------+----------------------+-----------+--------------+--------+-----+ |
|                                                      [ Verify Backup Media ]   |

Files
| [ ] Relocate all files to folder                                               |
|      Data file folder: [/var/opt/mssql/data        ] [...]                     |
|      Log file folder:  [/var/opt/mssql/data        ] [...]                     |
| +-------------------+-----------+----------------------+--------------------+  |
| | Logical File Name | File Type | Original File Name   | Restore As         |  |
| +-------------------+-----------+----------------------+--------------------+  |

Options
| Restore options                                                                |
|   [ ] Overwrite the existing database (WITH REPLACE)                           |
|   [ ] Preserve the replication settings (WITH KEEP_REPLICATION)                |
|   [ ] Restrict access to the restored database (WITH RESTRICTED_USER)          |
|   Recovery state: [RESTORE WITH RECOVERY                        ▾]             |
|   Standby file:   [                                  ] [...]                   |
| Tail-Log backup                                                                |
|   [ ] Take tail-log backup before restore     Backup file: [          ] [...]  |
| Server connections                                                             |
|   [ ] Close existing connections to destination database                       |
| Prompt                                                                         |
|   [ ] Prompt before restoring each backup                                      |
```

## 5. Controls
| Control | Notes |
| --- | --- |
| Source ▸ Database | Databases that have backup history in `msdb` (documented). |
| Source ▸ Device + `[...]` | Select backup devices dialog: media type `File`, list with Add (server file picker) / Remove / Contents. The Database list under it shows databases found in the selected files. |
| Destination ▸ Database | Editable combo: existing databases or a new name (documented). |
| Restore to / Timeline... | Default "last backup taken". Timeline dialog: radio buttons for "Last backup taken" and "Specific date and time" (`yyyy-MM-dd` / `HH:mm:ss`), visual backup interval bar and slider over the interval to pick a point in time, and a planned-sets summary †. Choosing a specific time emits `STOPAT` on `RESTORE LOG` statements. |
| Backup sets grid | Documented columns: Restore, Name, Component, Type, Server, Database, Position, First LSN, Last LSN, Checkpoint LSN, Full LSN, Start Date, Finish Date, Size, User Name, Expiration. Check boxes pick the sets; an invalid combination shows a banner error. TSDM's banner texts (no full backup, several full backups, differential not based on the full backup, broken log chain, file/partial sets) are best guesses †. |
| Verify Backup Media | Runs `RESTORE VERIFYONLY` on each checked set and reports one line per set in a message box: `<name> (position n) on <device>: valid.` or `…: not valid. <server message>` †. |
| Files grid | Restore As is editable (+ server folder picker that keeps the file name); "Relocate all files" rewrites every Restore As into the two folders. An edited Restore As wins until the destination name, relocation or the folders change. Empty or duplicate Restore As paths block OK † ("Every file needs a Restore As path." / "Two files cannot be restored to the same path."). |
| Recovery state | RESTORE WITH RECOVERY, RESTORE WITH NORECOVERY, RESTORE WITH STANDBY (enables Standby file; OK needs a file: "Enter a standby file for RESTORE WITH STANDBY." †). NORECOVERY disables Preserve the replication settings, which cannot be combined with it. |
| Tail-Log backup | Shown disabled until the could-priority tail-log feature lands; the tooltip suggests backing up the log first †. |
| Close existing connections | Runs only when the destination already exists. After the RESTORE statements, TSDM sets the database back to MULTI_USER if it is still online and single-user. This step also runs when a RESTORE fails (for example, without REPLACE), is stopped at the prompt or is cancelled; a database left Restoring is not touched †. |
| Prompt before restoring each backup | Yes / No before every backup set after the first: "Restore backup set '`<name>`' (position n) from `<device>`?" †. No stops; the notice reads "The restore of database '`<db>`' stopped before backup set '`<name>`' (position n). The database is left in the Restoring state." †. |

## 6. Menus & context menus
Script menu. Entries: Databases ▸ Restore Database...; database ▸ Tasks ▸ Restore ▸ Database....

## 7. Behavior
1. Choosing a source builds the plan automatically: newest full backup, newest differential
   based on it, then the log chain up to the target time.
2. When the destination name differs from the source and Restore As paths collide with existing
   files, a banner warns; "Relocate all files" or editing paths resolves it. New-name restores
   default Restore As to `<default data/log path>/<new name>[_log].mdf|ldf`. TSDM names further
   files `<new name>_1.ndf`… and `<new name>_log1.ldf`…, and FILESTREAM / full-text containers
   `<new name>_<logical name>` †. The banner appears when a Restore As path is a file of the
   source database while that database exists on the server: "Restore As uses files of database
   '`<db>`' (`<path>`). The restore fails while that database is online; relocate the files or
   edit Restore As." †
3. OK executes the `RESTORE` statements in order with `STATS = 5`, showing overall progress;
   all but the last use NORECOVERY. "Prompt before restoring each backup" asks between steps.
4. Restoring over an existing database without REPLACE fails with the server's error; with
   active connections and without "Close existing connections" it fails with "exclusive access
   could not be obtained".
5. Success: "Database '`<name>`' restored successfully." †, Databases folder refreshes.
6. The source notes restores from older engine versions upgrade the database and that restoring
   to an older engine version is not possible; errors are surfaced as-is.
7. Restore Files and Filegroups and Restore Transaction Log variants are `could`.

## 8. Keyboard shortcuts
DLG-002.

## 9. SQL it runs
```sql
-- history (disk media, first stripe; logins without msdb read access get an empty list †)
SELECT bs.backup_set_id, bs.name, bs.type, bs.server_name, bs.database_name, bs.position,
       bs.first_lsn, bs.last_lsn, bs.checkpoint_lsn, bs.database_backup_lsn,
       bs.backup_start_date, bs.backup_finish_date, bs.backup_size, bs.user_name, bs.expiration_date,
       bmf.physical_device_name
FROM msdb.dbo.backupset bs JOIN msdb.dbo.backupmediafamily bmf ON bmf.media_set_id = bs.media_set_id
WHERE bs.database_name = @db AND bmf.device_type IN (2, 102) AND bmf.family_sequence_number = 1
  AND NULLIF(bmf.physical_device_name, N'') IS NOT NULL
ORDER BY bs.backup_finish_date, bs.position;
-- device
RESTORE HEADERONLY FROM DISK = N'…';   RESTORE FILELISTONLY FROM DISK = N'…' WITH FILE = n;
-- restore
USE [master];
ALTER DATABASE [Sales_copy] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;      -- close connections
RESTORE DATABASE [Sales_copy] FROM DISK = N'…/Sales.bak' WITH FILE = 1,
    MOVE N'Sales' TO N'/var/opt/mssql/data/Sales_copy.mdf',
    MOVE N'Sales_log' TO N'/var/opt/mssql/data/Sales_copy_log.ldf',
    NORECOVERY, REPLACE, STATS = 5;
RESTORE DATABASE [Sales_copy] FROM DISK = N'…/Sales_diff.bak' WITH FILE = 1, RECOVERY, STATS = 5;
USE [master];                                                       -- after close connections,
IF EXISTS (SELECT 1 FROM sys.databases WHERE name = N'Sales_copy'   -- also when a RESTORE fails
           AND user_access = 1 AND state = 0)
    ALTER DATABASE [Sales_copy] SET MULTI_USER;
-- MOVE (files whose Restore As differs), REPLACE and RESTRICTED_USER go on the first statement;
-- KEEP_REPLICATION and RECOVERY | NORECOVERY | STANDBY = N'…' on the last; all others NORECOVERY.
SELECT SERVERPROPERTY('InstanceDefaultDataPath'), SERVERPROPERTY('InstanceDefaultLogPath');
RESTORE VERIFYONLY FROM DISK = N'…' WITH FILE = n;
```

## 10. Linux adaptation
All file paths are server paths; when restoring a backup taken on a Windows-hosted engine onto
a Linux-hosted one (or the reverse), the original file names use the other OS's syntax, so
"Relocate all files to folder" is pre-checked with the server's default folders †. TSDM treats a
path with a drive letter or a `\\` prefix as Windows syntax and compares it with the server's
default data folder. No tape or URL media.

## 11. Acceptance criteria
- [ ] Restore Database... opens the dialog with pages General, Files, Options.
- [ ] Selecting a backup file as Device lists its backup sets with the documented columns and proposes a plan.
- [ ] Typing a new destination name and relocating files restores a copy alongside the original.
- [ ] Overwriting an existing database requires the REPLACE option.
- [ ] Close existing connections allows restoring over a database in use.
- [ ] RESTORE WITH NORECOVERY leaves the database in the Restoring state (shown in Object Explorer).
- [ ] Script produces the RESTORE statements with MOVE clauses.
- [ ] Verify Backup Media reports valid/invalid for the selected sets.

## 12. Dependencies
DLG-002, DLG-005 (server file picker), OE-004, P2-011.

## 13. Sources
- https://learn.microsoft.com/sql/relational-databases/backup-restore/restore-database-general-page
- https://learn.microsoft.com/sql/relational-databases/backup-restore/restore-database-files-page
- https://learn.microsoft.com/sql/relational-databases/backup-restore/restore-database-options-page
