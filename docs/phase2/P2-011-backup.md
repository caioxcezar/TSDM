# P2-011 Back Up Database

## 1. ID & name
`P2-011` Back Up Database dialog

## 2. Purpose
Creates full, differential or transaction log backups of a database to disk files on the server.

## 3. Phase / Priority
Phase 2. Priority: should.

## 4. Layout
Task dialog (DLG-002), title `Back Up Database - <database>`. Pages (documented): **General**,
**Media Options**, **Backup Options**.

```
General
| Source                                                                    |
|   Database:        [Sales                          ▾]                     |
|   Recovery model:  [FULL                            ]  (read-only)        |
|   Backup type:     [Full                           ▾]                     |
|   [ ] Copy-only backup                                                    |
|   Backup component:  (•) Database   ( ) Files and filegroups: [    ] [...]|
| Destination                                                               |
|   Back up to:      [Disk                           ▾]                     |
|   +--------------------------------------------------------+ [ Add... ]   |
|   | /var/opt/mssql/data/Sales.bak                          | [ Remove ]   |
|   +--------------------------------------------------------+ [ Contents ] |

Media Options
| Overwrite media                                                           |
|   (•) Back up to the existing media set                                   |
|        (•) Append to the existing backup set                              |
|        ( ) Overwrite all existing backup sets                             |
|        [ ] Check media set name and backup set expiration                 |
|            Media set name: [                 ]                            |
|   ( ) Back up to a new media set, and erase all existing backup sets      |
|        New media set name:        [                 ]                     |
|        New media set description: [                 ]                     |
| Reliability                                                               |
|   [ ] Verify backup when finished                                         |
|   [ ] Perform checksum before writing to media                            |
|   [ ] Continue on error                                                   |
| Transaction log   (enabled for Backup type = Transaction Log)             |
|   (•) Truncate the transaction log                                        |
|   ( ) Back up the tail of the log, and leave the database in the          |
|       restoring state                                                     |

Backup Options
| Backup set                                                                |
|   Name:        [Sales-Full Database Backup            ]                   |
|   Description: [                                      ]                   |
|   Backup set will expire:  (•) After: [0   ⇅] days   ( ) On: [date   📅]  |
| Compression                                                               |
|   Set backup compression: [Use the default server setting       ▾]        |
| Encryption                                                                |
|   [ ] Encrypt backup   Algorithm: [AES 256 ▾]  Certificate or key: [   ▾] |
```

## 5. Controls
| Control | Values / default | Notes |
| --- | --- | --- |
| Database | all online databases; default = the node's | Changing it reloads recovery model and default name. |
| Backup type | Full, Differential, Transaction Log | Transaction Log hidden for SIMPLE recovery; only Full for `master` (documented restrictions). |
| Copy-only backup | off | Disabled for Differential. |
| Backup component | Database | Files and filegroups opens a check tree of filegroups/files. |
| Back up to | Disk | Tape and URL are not offered (out of scope). |
| Add... | — | Select Backup Destination: `File name:` + server file picker (DLG-005 picker in file mode, filter `*.bak;*.trn`) or `Backup device:` list. Up to 64 destinations. |
| Remove / Contents | — | Contents lists the backup sets already in the selected file (name, type, date, size, position) in a `Backup Media Contents` † window. |
| Set backup compression | Use the default server setting / Compress backup / Do not compress backup | Documented values. |
| Algorithm | AES 128, AES 192, AES 256, Triple DES | Encryption requires "new media set" (the box is disabled otherwise). |
| Name | `<db>-<Type> Database Backup` | |

Default destination: `<server default backup directory>/<database>.bak`.

## 6. Menus & context menus
Script menu (DLG-002). Entry: database ▸ Tasks ▸ Back Up....

## 7. Behavior
1. OK runs one `BACKUP` statement with `STATS = 10`; the Progress panel shows `Executing (n%)`
   from the progress messages; `Stop action now` cancels the statement.
2. Success: message box "The backup of database '`<db>`' completed successfully." †, dialog
   closes.
3. Verify on: a `RESTORE VERIFYONLY` follows; its failure is reported separately. TSDM runs it as a
   second statement after the backup succeeds: it reads the newest backup set position for the
   database from `msdb.dbo.backupset` and verifies that set on every destination (adding
   `CHECKSUM` when Perform checksum is on). A failure shows "The backup of database '`<db>`'
   completed, but its verification failed: `<server error>`" † in the error dialog, and the
   dialog stays open. Script shows the backup statement, `GO`, then the verification batch.
4. Tail-log option leaves the database in RESTORING state; a confirmation warns about it. TSDM asks
   with Yes / No before running anything †; No keeps the dialog open.
5. Media Options and Backup Options †: Check media set name applies only to the existing media set
   (`NOSKIP`, plus `MEDIANAME` when a name is entered); otherwise `SKIP`. Encrypt backup is
   available only with a new media set, and the page says so while it is unavailable. Backup set
   Name follows `<db>-<Type> Database Backup` until edited; clearing it restores the default.
   After `0` days means no `RETAINDAYS`; On a date writes `EXPIREDATE` as an ISO date. The engine
   refuses to append a compressed backup to an uncompressed media set or the reverse; TSDM leaves
   that error to the server, and a new media set avoids it.
6. The Script button produces the exact statement (documented tutorial example).
7. Errors per DLG-002.

## 8. Keyboard shortcuts
DLG-002.

## 9. SQL it runs
```sql
BACKUP DATABASE [Sales] TO DISK = N'/var/opt/mssql/data/Sales.bak'
WITH NOFORMAT, NOINIT, NAME = N'Sales-Full Database Backup', SKIP, NOREWIND, NOUNLOAD,
     COMPRESSION, CHECKSUM, STATS = 10;
-- differential: WITH DIFFERENTIAL, …      log: BACKUP LOG [Sales] TO DISK = … [WITH NORECOVERY]
-- copy-only: COPY_ONLY   overwrite: INIT   new media set: FORMAT, MEDIANAME = N'…'
-- expiry: RETAINDAYS = n | EXPIREDATE = N'…'   encryption: ENCRYPTION(ALGORITHM = AES_256, SERVER CERTIFICATE = [c])
RESTORE VERIFYONLY FROM DISK = N'…' WITH FILE = <position>[, CHECKSUM];   -- Linux: no NOUNLOAD, NOREWIND
-- reliability: CHECKSUM, CONTINUE_AFTER_ERROR   check media: NOSKIP [, MEDIANAME = N'…']
-- description: DESCRIPTION = N'…'   new media set description: MEDIADESCRIPTION = N'…'
```
Reads: `sys.databases` (recovery model), `SERVERPROPERTY('InstanceDefaultBackupPath')` (NULL before
SQL Server 2019: falls back to the instance `BackupDirectory` registry value, then `InstanceDefaultDataPath`),
`RESTORE HEADERONLY` (Contents), `sys.backup_devices`, `master.sys.certificates`,
`master.sys.asymmetric_keys` (excluding `##` system objects), `msdb.dbo.backupset` (verify).

## 10. Linux adaptation
Destination paths are server paths chosen with the server file picker; tape controls ("Unload
the tape", "Rewind") are not shown. `NOREWIND, NOUNLOAD` are omitted from generated statements.

## 11. Acceptance criteria
- [ ] Tasks ▸ Back Up... opens the dialog with pages General, Media Options, Backup Options and a default disk destination.
- [ ] Backup type offers Full and Differential, plus Transaction Log unless the recovery model is SIMPLE.
- [ ] OK creates the backup file on the server and reports success; progress percent is shown while running.
- [ ] Script produces a `BACKUP DATABASE … TO DISK` statement reflecting the chosen options.
- [ ] Overwrite all existing backup sets adds `INIT`.
- [ ] Compression choice adds `COMPRESSION` or `NO_COMPRESSION`.
- [ ] Verify backup when finished runs a verification after the backup.
- [ ] No tape or URL options exist.

## 12. Dependencies
DLG-002, DLG-005 (server file picker), OE-004.

## 13. Sources
- https://learn.microsoft.com/sql/relational-databases/backup-restore/back-up-database-general-page
- https://learn.microsoft.com/sql/relational-databases/backup-restore/back-up-database-media-options-page
- https://learn.microsoft.com/sql/relational-databases/backup-restore/back-up-database-backup-options-page
- https://learn.microsoft.com/ssms/tutorials/scripting-ssms (scripting a backup)
