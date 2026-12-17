# DLG-003 Server Properties

## 1. ID & name
`DLG-003` Server Properties dialog

## 2. Purpose
Shows instance-level facts and lets an administrator change server configuration options
(memory, connections, defaults, security mode, advanced options).

## 3. Phase / Priority
Phase 1. Priority: must for the General page (read-only); should for Memory, Security,
Connections, Database Settings, Advanced; could for Processors and Permissions.

Source: the version 22 server-properties pages on the live site (saved in
`research/live/ssms_server-properties_*.txt`), which supersede the repository pages where they
differ. The version 21 "Misc Server Settings" page no longer exists in version 22; its items are
on Connections and Advanced.

## 4. Layout
Task dialog (DLG-002), title `Server Properties - <server>`. Pages, in order: **General**,
**Memory**, **Processors**, **Security**, **Connections**, **Database Settings**, **Advanced**,
**Permissions**. (The version 22 FILESTREAM rows live on **Advanced**.)

The Memory, Processors, Connections, Database Settings and Advanced pages have, at the bottom,
two radio buttons: `(•) Configured values` `( ) Running values` (Security and Permissions do not;
D-SRVPROPS). Running shows the values in effect (read-only). The General page ends with a yellow
strip, warning icon and the text `Changes to server properties and settings may affect the
performance, security, and availability of this SQL Server instance. Before making any such
changes, consult the product documentation.`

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
|   Index creation memory (in KB, 0 = dynamic memory): [0     ⇅]  |  (values 1–703 are replaced by 704)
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
| Server proxy account                                            |
|   [ ] Enable server proxy account                               |
|       Proxy account: [            ]  Password: [••••••••]       |
| Options                                                         |
|   [ ] Enable Common Criteria compliance                         |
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
|   Backup: [/var/opt/mssql/data              ] [...]             |
```
(The reference's tape wait options — wait indefinitely, try once, try for minutes — are dropped
with tape support.)

### Advanced page
Property grid with categories and rows (version 22 names):
- **Containment**: Enable Contained Databases
- **FILESTREAM**: FILESTREAM Access Level (Disabled / Transact-SQL access enabled / Full access
  enabled); FILESTREAM Share Name (read-only)
- **Miscellaneous**: Allow Triggers to Fire Others; Blocked Process Threshold (0–86,400);
  Boost SQL Server Priority; Cursor Threshold; Default Full-Text Language; Default Language;
  Full-Text Upgrade Option (Import / Rebuild / Reset); Max Text Replication Size; Optimize for Ad
  hoc Workloads; Scan for Startup Procs; Two Digit Year Cutoff; Use Windows fibers (lightweight
  pooling)
- **Network**: Network Packet Size; Remote Login Timeout
- **Parallelism**: Cost Threshold for Parallelism; Locks; Max Degree of Parallelism; Query Wait

### Processors page (could)
Version 22 layout: **Enable processors** — a tree grid `Processor | Processor Affinity | I/O
Affinity` grouped by NUMA node, with check boxes (enabled only with more than one processor);
`[x] Automatically set processor affinity mask for all processors`; `[x] Automatically set I/O
affinity mask for all processors`. **Threads** — `Maximum worker threads` (0 = dynamic).
Configured/Running values radios. TSDM uses the visible SQL Server schedulers for the NUMA
groups and the running processor mask. Editing processor affinity requires at least two visible
processors. The legacy I/O mask is editable on Windows-hosted engines when all processor IDs
fit the engine's mask options.

### Permissions page (could)
Same grid as DLG-007 Securables, scoped to the server.

## 5. Controls
Each labelled field above is a control; types as drawn (spin box, check box, radio, check list,
text + browse button, property grid row). Defaults are the server's current configured values.

Default connection options check list (documented names, in this order): disable deferred
constraint checking, implicit transactions, cursor close on commit, ansi warnings, ansi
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
   restores pending edits. If a changed value still differs from its running value after OK,
   the server must be restarted (documented).
2a. Switching server authentication mode while the `sa` password is blank prompts for an `sa`
   password; enabling mixed mode does not enable the `sa` login (documented).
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
SELECT cpu_id, parent_node_id, is_online FROM sys.dm_os_schedulers
WHERE status IN (N'VISIBLE ONLINE', N'VISIBLE OFFLINE');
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
Processor affinity uses `ALTER SERVER CONFIGURATION SET PROCESS AFFINITY`. Worker threads
and I/O affinity use `sp_configure`.
Authentication mode / audit level: `EXEC xp_instance_regwrite … N'LoginMode' | N'AuditLevel'`.
Default locations: same mechanism with `DefaultData`, `DefaultLog`, `BackupDirectory`.

## 10. Linux adaptation
- All options are engine settings and are shown for any engine host. On Linux-hosted engines the
  engine rejects some of them (fibers, priority boost, proxy account, C2/Common Criteria); the
  server error is shown on OK.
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
- [ ] No tape controls are present; the Processors page shows the affinity grid and Maximum worker threads.
- [ ] Security shows Server authentication, Login auditing, Server proxy account and Options (Common Criteria, C2, cross database ownership chaining).

## 12. Dependencies
DLG-002, SH-008, OE-004.

## 13. Sources
- Reference captures (version 22.12, 2026-11-17): `docs/reference-captures/dialogs.md` D-FRAME, D-SRVPROPS (all eight pages).
- https://learn.microsoft.com/ssms/server-properties/server-properties-window (version 22)
- https://learn.microsoft.com/ssms/server-properties/general-page, memory-page, processors-page, security-page, connections-page, database-settings-page, advanced-page, permissions-page (version 22)
- https://learn.microsoft.com/sql/database-engine/configure-windows/server-properties-general-page
- https://learn.microsoft.com/sql/database-engine/configure-windows/server-properties-memory-page
- https://learn.microsoft.com/sql/database-engine/configure-windows/server-properties-processors-page
- https://learn.microsoft.com/sql/database-engine/configure-windows/server-properties-security-page
- https://learn.microsoft.com/sql/database-engine/configure-windows/server-properties-connections-page
- https://learn.microsoft.com/sql/database-engine/configure-windows/server-properties-database-settings-page
- https://learn.microsoft.com/sql/database-engine/configure-windows/server-properties-advanced-page
- https://learn.microsoft.com/ssms/configure-login-auditing-sql-server-management-studio
- https://learn.microsoft.com/ssms/tutorials/ssms-tricks (server properties screenshot)
