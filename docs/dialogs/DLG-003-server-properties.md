# DLG-003 Server Properties

## 1. ID & name
`DLG-003` Server Properties dialog

## 2. Purpose
Shows instance-level facts and lets an administrator change server configuration options
(memory, connections, defaults, security mode, advanced options).

## 3. Phase / Priority
Phase 1. Priority: must for the General page (read-only); should for Memory, Security,
Connections, Database Settings, Advanced; could for Processors and Permissions.

## 4. Layout
Task dialog (DLG-002), title `Server Properties - <server>`. Pages, in order: **General**,
**Memory**, **Processors**, **Security**, **Connections**, **Database Settings**, **Advanced**,
**Permissions**. (The reference also has Misc Server Settings/FILESTREAM items inside these
pages; FILESTREAM settings are omitted.)

Pages other than General have, at the bottom, two radio buttons: `(•) Configured values`
`( ) Running values`. Running shows the values in effect (read-only).

### General page
```
| ⊟ (property grid, read-only)                                   |
|   Name                 | srv01                                  |
|   Product              | <product and edition string>           |
|   Operating System     | Ubuntu 22.04.4 LTS                     |
|   Platform             | Linux (x64)                            |
|   Version              | 16.0.4135.4                            |
|   Language             | English (United States)                |
|   Memory               | 32768 MB                               |
|   Processors           | 16                                     |
|   Root Directory       | /var/opt/mssql                         |
|   Server Collation     | SQL_Latin1_General_CP1_CI_AS           |
|   Is Clustered         | False                                  |
|   Is HADR Enabled      | False                                  |
|-----------------------------------------------------------------|
| Name                                                            |
| Name of the server and instance.                                |   description field
```

### Memory page
```
| Server memory options                                           |
|   Minimum server memory (in MB):   [0            ⇅]             |
|   Maximum server memory (in MB):   [2147483647   ⇅]             |
| Other memory options                                            |
|   Index creation memory (in KB, 0 = dynamic memory): [0     ⇅]  |
|   Minimum memory per query (in KB):                  [1024  ⇅]  |
| (•) Configured values   ( ) Running values                      |
```

### Security page
```
| Server authentication                                           |
|   ( ) Windows Authentication mode                               |
|   (•) SQL Server and Windows Authentication mode                |
| Login auditing                                                  |
|   ( ) None   (•) Failed logins only                             |
|   ( ) Successful logins only                                    |
|   ( ) Both failed and successful logins                         |
| Options                                                         |
|   [ ] Enable C2 audit tracing                                   |
|   [ ] Cross database ownership chaining                         |
```

### Connections page
```
| Connections                                                     |
|   Maximum number of concurrent connections (0 = unlimited): [0] |
|   [ ] Use query governor to prevent long-running queries [0   ] |
|   Default connection options:                                   |
|   +-----------------------------------------------+             |
|   | [ ] implicit transactions                     |  check list |
|   | [ ] cursor close on commit                    |             |
|   | [ ] ansi warnings  ...                        |             |
|   +-----------------------------------------------+             |
| Remote server connections                                       |
|   [x] Allow remote connections to this server                   |
|   Remote query timeout (in seconds, 0 = no timeout): [600   ⇅]  |
|   [ ] Require distributed transactions for server-to-server ... |
```

### Database Settings page
```
| Default index fill factor:                [0   ⇅]                |
| Backup and restore                                              |
|   Default backup media retention (in days): [0 ⇅]               |
|   [ ] Compress backup     [ ] Backup checksum                   |
| Recovery                                                        |
|   Recovery interval (minutes):            [0   ⇅]                |
| Database default locations                                      |
|   Data:   [/var/opt/mssql/data              ] [...]             |
|   Log:    [/var/opt/mssql/data              ] [...]             |
|   Backup: [/var/opt/mssql/data              ] [...] †           |
```
(The reference's tape wait options — wait indefinitely, try once, try for minutes — are dropped
with tape support.)

### Advanced page
Property grid with categories and rows (documented names):
- **Containment**: Enable Contained Databases †
- **Miscellaneous**: Allow Triggers to Fire Others; Blocked Process Threshold; Cursor Threshold;
  Default Full-Text Language; Default Language; Max Text Replication Size; Scan for Startup
  Procs; Two Digit Year Cutoff; Optimize for Ad hoc Workloads †
- **Network**: Network Packet Size; Remote Login Timeout
- **Parallelism**: Cost Threshold for Parallelism; Locks; Max Degree of Parallelism; Query Wait

### Processors page (could)
Read-only display of processor count and affinity (auto), plus editable `Maximum worker
threads` (0). Affinity editing, "Boost priority" and fibers are not offered.

### Permissions page (could)
Same grid as DLG-007 Securables, scoped to the server.

## 5. Controls
Each labelled field above is a control; types as drawn (spin box, check box, radio, check list,
text + browse button, property grid row). Defaults are the server's current configured values.

Default connection options check list (documented names, in this order): disable deferred
constraint checking †, implicit transactions, cursor close on commit, ansi warnings, ansi
padding, ansi nulls, arithmetic abort, arithmetic ignore, quoted identifier, no count, ansi null
default on, ansi null default off, concat null yields null, numeric round abort, xact abort.

Browse `[...]` buttons open a **server-side** folder picker: a tree of the server's file system
(DLG-005 §7), because paths are on the server machine.

Validation: min memory ≤ max memory; numeric ranges per option (`sys.configurations.minimum` /
`maximum`).

## 6. Menus & context menus
Property grid context menu (SH-008). Script menu (DLG-002).

## 7. Behavior
1. General is read-only. Other pages are editable only for logins with `ALTER SETTINGS`
   (sysadmin/serveradmin); otherwise disabled.
2. Switching to **Running values** disables editing and shows `value_in_use`; switching back
   restores pending edits.
3. OK builds one batch of `sp_configure` calls for changed options, followed by `RECONFIGURE`.
   Advanced options are bracketed by enabling `show advanced options` when needed.
4. Options that need a restart: after success show "Some of your configuration changes will not
   take effect until the server is restarted." †
5. Changing server authentication mode or login auditing shows the same restart notice
   (documented requirement) and on Linux-hosted engines is written via the extended procedure;
   if that fails the error explains to use the server's configuration utility.
6. Errors per DLG-002.

## 8. Keyboard shortcuts
DLG-002.

## 9. SQL it runs
Read:
```sql
SELECT SERVERPROPERTY('ServerName'), SERVERPROPERTY('Edition'), SERVERPROPERTY('ProductVersion'),
       SERVERPROPERTY('Collation'), SERVERPROPERTY('IsClustered'), SERVERPROPERTY('IsHadrEnabled'),
       SERVERPROPERTY('InstanceDefaultDataPath'), SERVERPROPERTY('InstanceDefaultLogPath');
SELECT host_platform, host_distribution, host_release FROM sys.dm_os_host_info;   -- engine 14+
SELECT cpu_count, physical_memory_kb FROM sys.dm_os_sys_info;
SELECT name, value, value_in_use, minimum, maximum, is_dynamic, is_advanced FROM sys.configurations;
SELECT name FROM sys.syslanguages WHERE langid = (SELECT value FROM sys.configurations WHERE name = 'default language');
```
Write (example):
```sql
EXEC sys.sp_configure N'show advanced options', N'1'; RECONFIGURE WITH OVERRIDE;
EXEC sys.sp_configure N'max server memory (MB)', N'8192';
EXEC sys.sp_configure N'cost threshold for parallelism', N'50';
RECONFIGURE WITH OVERRIDE;
EXEC sys.sp_configure N'show advanced options', N'0'; RECONFIGURE WITH OVERRIDE;
```
`user options` is written as the bit mask of the checked default connection options.
Authentication mode / audit level: `EXEC xp_instance_regwrite … N'LoginMode' | N'AuditLevel'`.
Default locations: same mechanism with `DefaultData`, `DefaultLog`, `BackupDirectory`.

## 10. Linux adaptation
- Server proxy account, processor/I-O affinity masks, priority boost, fibers: not shown.
- "Operating System" and "Platform" come from `sys.dm_os_host_info` so Linux-hosted engines show
  their distribution.
- All path fields hold **server** paths in the server's syntax (may be `/var/opt/…` or
  `C:\…`); TSDM never validates them against the local file system.

## 11. Acceptance criteria
- [ ] Server ▸ Properties opens `Server Properties - <server>` on the General page.
- [ ] General lists Name, Product, Operating System, Platform, Version, Language, Memory, Processors, Root Directory, Server Collation, Is Clustered, Is HADR Enabled, all read-only.
- [ ] The page list shows General, Memory, Processors, Security, Connections, Database Settings, Advanced, Permissions.
- [ ] Changing Maximum server memory and pressing Script produces `sp_configure N'max server memory (MB)'` followed by `RECONFIGURE`.
- [ ] OK applies the change; reopening shows the new configured value.
- [ ] Running values shows values in use and disables editing.
- [ ] Minimum memory greater than maximum is rejected with a message.
- [ ] A non-admin login sees all pages read-only with OK disabled.
- [ ] Changing the authentication mode shows the restart notice.
- [ ] No affinity, proxy account or tape controls are present.

## 12. Dependencies
DLG-002, SH-008, OE-004.

## 13. Sources
- https://learn.microsoft.com/sql/database-engine/configure-windows/server-properties-general-page
- https://learn.microsoft.com/sql/database-engine/configure-windows/server-properties-memory-page
- https://learn.microsoft.com/sql/database-engine/configure-windows/server-properties-processors-page
- https://learn.microsoft.com/sql/database-engine/configure-windows/server-properties-security-page
- https://learn.microsoft.com/sql/database-engine/configure-windows/server-properties-connections-page
- https://learn.microsoft.com/sql/database-engine/configure-windows/server-properties-database-settings-page
- https://learn.microsoft.com/sql/database-engine/configure-windows/server-properties-advanced-page
- https://learn.microsoft.com/ssms/configure-login-auditing-sql-server-management-studio
- https://learn.microsoft.com/ssms/tutorials/ssms-tricks (server properties screenshot)
