# Reference captures: dialogs

Facts transcribed from the running reference app, version 22.12 (build 22.12.12405.243), English
(United States) UI, 1920×1080 at 100% scaling, on 2026-11-16. Screenshots are local only
(`research/captures/`, not committed). Sizes are approximate physical pixels.

## Connect (modern connection dialog)

### D-CONNECT-HISTORY — Connect dialog, History tab (default)
Screenshot: research/captures/D-CONNECT-HISTORY.png (local only)
Opened by File ▸ Connect Object Explorer..., by the Object Explorer toolbar's plug button, and
at startup. Size ≈ 507×712. Title is drawn inside the client area as a large heading `Connect`;
the caption row has only a maximize button and a close button (no minimize, no icon).

```
+----------------------------------------------------------+
| Connect                                        [□] [x]   |
|  History   Browse                                   [◧]  |
|  [Type here to filter the list                   ] [...] |
|  v Favorites                                             |
|      No favorite connections                             |
|  v Recent Connections (2)                                |
|    |[db] DESKTOP-9OIGKR1, <default> (DESKTOP-..\VMUser)  |
|     [db] (localdb)\MSSQLLocalDB, <default> (..\VMUser)   |
|  ------------------------------------------------------  |
|  Connection Properties   Connection String               |
|   Server Name              [DESKTOP-9OIGKR1          v]  |
|   Authentication           [Windows Authentication   v]  |
|   User Name                [DESKTOP-9OIGKR1\VMUser    ]  |
|   Password                 [                          ]  |
|                            [ ] Remember Password         |
|   Database Name            [<default>                v]  |
|   Encrypt                  [Mandatory                v]  |
|                            [x] Trust Server Certificate  |
|   Host Name In Certificate [                          ]  |
|                                           [Advanced...]  |
|   Custom Properties -----------------------------------  |
|   Name                     [                          ]  |
|   Color                    [<default>     v] [Custom...] [swatch] |
|  ------------------------------------------------------  |
|  [Reset]                           [Connect]  [Cancel]   |
+----------------------------------------------------------+
```

| # | Control | Type | Label (exact) | Default | State | Notes |
|---|---------|------|---------------|---------|-------|-------|
| 1 | Upper tabs | tab strip | `History`, `Browse` | History | enabled | selected tab is underlined |
| 2 | Layout toggle | icon button | (half-filled square icon, top right) | | enabled | not activated during capture; tooltip not read |
| 3 | Filter box | text | placeholder `Type here to filter the list` | empty | enabled | |
| 4 | More | button | `...` | | enabled | opens menu D-CONNECT-MORE |
| 5 | Favorites | collapsible group | `Favorites` | expanded | | empty text: `No favorite connections` |
| 6 | Recent | collapsible group | `Recent Connections (2)` | expanded | | count in parentheses; rows are `<server>, <database> (<user>)` with a database-cylinder icon; the selected row has a vertical accent bar at its left |
| 7 | Lower tabs | tab strip | `Connection Properties`, `Connection String` | Connection Properties | enabled | |
| 8 | Server Name | editable combo | `Server Name` | last used server | enabled | text selected on open |
| 9 | Authentication | drop-down | `Authentication` | `Windows Authentication` | enabled | list: D-CONNECT-AUTH |
| 10 | User Name | text | `User Name` | `<machine>\<user>` | disabled with Windows Authentication | enabled and empty with SQL Server Authentication |
| 11 | Password | password box | `Password` | empty | disabled with Windows Authentication | masked with dots |
| 12 | Remember Password | check box | `Remember Password` | unchecked | disabled with Windows Authentication | |
| 13 | Database Name | editable combo | `Database Name` | `<default>` | enabled | |
| 14 | Encrypt | drop-down | `Encrypt` | `Mandatory` | enabled | list: D-CONNECT-ENCRYPT |
| 15 | Trust Server Certificate | check box | `Trust Server Certificate` | checked on this machine | enabled | |
| 16 | Host Name In Certificate | text | `Host Name In Certificate` | empty | enabled | capital `In` |
| 17 | Advanced | button | `Advanced...` | | enabled | opens D-CONNECT-ADVANCED |
| 18 | group header | label with rule | `Custom Properties` | | | |
| 19 | Name | text | `Name` | empty | enabled | |
| 20 | Color | drop-down | `Color` | `<default>` | enabled | list: D-CONNECT-COLOR |
| 21 | Custom | button | `Custom...` | | enabled | followed by a small square color swatch |
| 22 | Reset | button | `Reset` | | enabled | bottom left |
| 23 | Connect | default button | `Connect` | | enabled | dark filled (accent) button |
| 24 | Cancel | button | `Cancel` | | enabled | |

While connecting (D-CONNECT-CONNECTING): a spinner and the text `Connecting...` appear at the
bottom left in place of `Reset`, the `Connect` button is disabled, `Cancel` stays enabled.

### D-CONNECT-BROWSE — Connect dialog, Browse tab
Screenshot: research/captures/D-CONNECT-BROWSE.png (local only)
The filter box stays; the `...` button is not shown. Collapsed tree roots, in order:
`Local`, `Network`, `Azure`, `Fabric`, `Registered Servers`. (Not expanded during capture.)

### D-CONNECT-CONNSTR — Connect dialog, Connection String tab
Screenshot: research/captures/D-CONNECT-CONNSTR.png (local only)
| # | Control | Type | Label (exact) | Default | State |
|---|---------|------|---------------|---------|-------|
| 1 | caption | label | `Connection string (Note: Only ADO.NET connection strings are supported.)` | | |
| 2 | text | multi-line text box, ≈ 6 lines visible, wraps | | generated from the properties tab | enabled |
| 3 | Copy | button | `Copy` | | enabled |
| 4 | Paste | button | `Paste` | | enabled |
| 5 | Apply | button | `Apply` | | enabled |
| 6 | Reset | button | `Reset` | | enabled |

The `Custom Properties` group (Name, Color, Custom...) and the bottom buttons stay visible below.
Generated text for the default properties (one line, wrapped):
`Data Source=DESKTOP-9OIGKR1;Integrated Security=True;Persist Security Info=False;Pooling=False;MultipleActiveResultSets=False;Encrypt=True;TrustServerCertificate=True;Application Name="SQL Server Management Studio";Command Timeout=0`

### D-CONNECT-AUTH — Authentication list
Screenshot: research/captures/D-CONNECT-AUTH.png (local only)
1. `Windows Authentication`
2. `SQL Server Authentication`
3. `Microsoft Entra Password`
4. `Microsoft Entra Integrated`
5. `Microsoft Entra MFA`
6. `Microsoft Entra Managed Identity`
7. `Microsoft Entra Service Principal`
8. `Microsoft Entra Default`

D-CONNECT-SQLAUTH (research/captures/D-CONNECT-SQLAUTH.png): with `SQL Server Authentication`
selected, User Name, Password and Remember Password become enabled; User Name starts empty.

### D-CONNECT-ENCRYPT — Encrypt list
Screenshot: research/captures/D-CONNECT-ENCRYPT.png (local only)
1. `Mandatory`
2. `Optional`
3. `Strict (Minimum SQL 2022 or Azure SQL)`

### D-CONNECT-COLOR — Color list
Screenshot: research/captures/D-CONNECT-COLOR.png (local only)
`<default>`, `Red`, `Green`, `Blue`, `Yellow`, `Orange`.

### D-CONNECT-MORE — `...` menu next to the filter box
Screenshot: research/captures/D-CONNECT-MORE.png, D-CONNECT-MORE-SORT.png (local only)
| # | Label (exact) | Submenu | State | Notes |
|---|---------------|---------|-------|-------|
| 1 | Clear Favorite Connections | | enabled | |
| 2 | Clear Recent Connections | | enabled | |
| — | separator | | | |
| 3 | Sort By | ▶ `Date Added` (checked), `Name` | enabled | |
| — | separator | | | |
| 4 | Import... | | enabled | |
| 5 | Export... | | enabled | |

### D-CONNECT-RECENT-CTX — context menu of a Recent Connections row
Screenshot: research/captures/D-CONNECT-RECENT-CTX.png (local only)
| # | Label (exact) | Submenu | State |
|---|---------------|---------|-------|
| 1 | Pin | | enabled |
| 2 | Remove from History | | enabled |
| — | separator | | |
| 3 | Clear Favorite Connections | | enabled |
| 4 | Clear Recent Connections | | enabled |
| — | separator | | |
| 5 | Sort By | ▶ | enabled |
| — | separator | | |
| 6 | Import... | | enabled |
| 7 | Export... | | enabled |

### D-CONNECT-ADVANCED — Advanced Properties
Screenshot: research/captures/D-CONNECT-ADVANCED.png, D-CONNECT-ADVANCED-MAX.png (maximized, all rows) (local only)
Modal child of Connect, heading `Advanced Properties`, ≈ 490×595, maximize and close buttons,
vertical scroll bar, buttons `OK` (default, accent) and `Cancel` at the bottom right.
Two-column form; group headers are labels followed by a horizontal rule.

| Group | Label (exact) | Type | Default | State |
|-------|---------------|------|---------|-------|
| Common | Command Timeout | text | `0` | enabled |
| Common | Connect Timeout | text | `15` | enabled |
| Always Encrypted | Enable Always Encrypted | drop-down | `False` | enabled |
| Always Encrypted | Enable Secure Enclaves | drop-down | `False` | disabled |
| Always Encrypted | Attestation Protocol | drop-down | `None` | disabled |
| Always Encrypted | Enclave Attestation URL | text | empty | enabled (appearance) |
| Advanced | Multiple Active Result Sets | drop-down | `False` | enabled |
| Advanced | Network Library | drop-down | empty | enabled |
| Advanced | Packet Size | text | `8000` | enabled |
| Advanced | Transaction Binding | drop-down | `Implicit Unbind` | enabled |
| Advanced | Type System Version | text | `Latest` | enabled |
| Connection Resiliency | Connect Retry Count | text | `1` | enabled |
| Connection Resiliency | Connect Retry Interval | text | `10` | enabled |
| Context | Application Name | text | `SQL Server Management Studio` | enabled |
| Context | Workstation ID | text | empty | enabled |
| Initialization | Application Intent | drop-down | `ReadWrite` | enabled |
| Initialization | Current Language | text | empty | enabled |
| Replication | Replication | drop-down | `False` | enabled |
| Security | IP Address Preference | drop-down | `IP v4 First` | enabled |
| Security | Server Certificate | text | empty | enabled |
| Source | Attach DB File Name | text | empty | enabled |
| Source | Failover Partner | text | empty | enabled |
| Source | Failover Partner SPN | text | empty | enabled |
| Source | Multi Subnet Failover | drop-down | `False` | enabled |
| Source | Server SPN | text | empty | enabled |
| Source | Transparent Network IP Resolution | drop-down | `True` | enabled |
| Source | User Instance | drop-down | `False` | enabled |

## Connect to Server (classic connection dialog)

Shown instead of the modern dialog when Options ▸ Connection Dialog ▸ Connection Experience is
`Classic` (values: `Classic`, `Modern`; default `Modern`. `Layout` values: `Vertical`,
`Horizontal`).

### D-CONNECT-CLASSIC — expanded state, Login tab
Screenshot: research/captures/D-CONNECT-CLASSIC.png (local only)
Classic framed modal dialog, title bar `Connect to Server` with a small connection icon and a
close button only. Expanded size ≈ 476×510; collapsed ≈ 476×343. Not resizable.
A banner area under the title bar shows the text `SQL Server` centered in a large font with a
thin orange gradient line under it.

```
+ Connect to Server ------------------------------- [x] +
|                     SQL Server                          |
|  ~~~~~~~~~~~~~ (orange line) ~~~~~~~~~~~~               |
| [Login][Connection Properties][Always Encrypted][Additional Connection Parameters] |
|  Server ---------------------------------------------   |
|   Server type:      [Database Engine            v] (disabled)
|   Server name:      [DESKTOP-9OIGKR1            v]      |
|   Authentication:   [Windows Authentication     v]      |
|      User name:     [DESKTOP-9OIGKR1\VMUser     v] (disabled)
|      Password:      [                            ] (disabled)
|                     [ ] Remember password (disabled)    |
|  Connection Security ---------------------------------  |
|   Encryption:       [Mandatory                  v]      |
|                     [ ] Trust server certificate        |
|   Host name in certificate: [                    ]      |
|                                                         |
|            [Connect] [Cancel] [Help] [Options <<]       |
+---------------------------------------------------------+
```

| # | Control | Type | Label (exact) | Default | State |
|---|---------|------|---------------|---------|-------|
| 1 | tab strip | tabs | `Login`, `Connection Properties`, `Always Encrypted`, `Additional Connection Parameters` | Login | only in the expanded state |
| 2 | group | label + rule | `Server` | | |
| 3 | Server type | drop-down | `Server type:` | `Database Engine` | disabled (opened from Object Explorer ▸ Connect) |
| 4 | Server name | editable combo | `Server name:` | last used | enabled, text selected |
| 5 | Authentication | drop-down | `Authentication:` | `Windows Authentication` | enabled; list D-CONNECT-CLASSIC-AUTH |
| 6 | User name | combo | `User name:` (indented) | `<machine>\<user>` | disabled with Windows Authentication |
| 7 | Password | password box | `Password:` (indented) | empty | disabled with Windows Authentication |
| 8 | Remember password | check box | `Remember password` | unchecked | disabled with Windows Authentication |
| 9 | group | label + rule | `Connection Security` | | expanded state only |
| 10 | Encryption | drop-down | `Encryption:` | `Mandatory` | enabled |
| 11 | Trust server certificate | check box | `Trust server certificate` | unchecked in this dialog | enabled |
| 12 | Host name in certificate | text | `Host name in certificate:` | empty | enabled |
| 13 | Connect | default button | `Connect` | | enabled |
| 14 | Cancel | button | `Cancel` | | enabled |
| 15 | Help | button | `Help` | | enabled |
| 16 | Options | button | `Options <<` (expanded) / `Options >>` (collapsed) | | toggles the two states |

### D-CONNECT-CLASSIC-COLLAPSED — collapsed state
Screenshot: research/captures/D-CONNECT-CLASSIC-COLLAPSED.png (local only)
No tab strip and no `Connection Security` group: only `Server type:`, `Server name:`,
`Authentication:`, `User name:`, `Password:`, `Remember password`, a horizontal rule, and the
four buttons with `Options >>`.

### D-CONNECT-CLASSIC-AUTH — Authentication list (classic order)
Screenshot: research/captures/D-CONNECT-CLASSIC-AUTH.png (local only)
1. `Windows Authentication`
2. `SQL Server Authentication`
3. `Microsoft Entra MFA`
4. `Microsoft Entra Password`
5. `Microsoft Entra Integrated`
6. `Microsoft Entra Service Principal`
7. `Microsoft Entra Managed Identity`
8. `Microsoft Entra Default`

(Same eight methods as the modern dialog, in a different order.)

### D-CONNECT-CLASSIC-CONNPROPS — Connection Properties tab
Screenshot: research/captures/D-CONNECT-CLASSIC-CONNPROPS.png (local only)
| # | Control | Type | Label (exact) | Default | State |
|---|---------|------|---------------|---------|-------|
| 1 | caption | label | `Type or select the name of the database for the connection.` | | |
| 2 | Connect to database | editable combo | `Connect to database:` | `<default>` | enabled |
| 3 | group | label + rule | `Network` | | |
| 4 | Network protocol | drop-down | `Network protocol:` | `<default>` | enabled |
| 5 | Network packet size | spin box + unit | `Network packet size:` … `bytes` | `4096` | enabled |
| 6 | group | label + rule | `Connection` | | |
| 7 | Connection time-out | spin box + unit | `Connection time-out:` … `seconds` | `30` | enabled |
| 8 | Execution time-out | spin box + unit | `Execution time-out:` … `seconds` | `0` | enabled |
| 9 | Use custom color | check box + color swatch | `Use custom color:` | unchecked | enabled |
| 10 | Select | button | `Select...` | | disabled until 9 is checked |
| 11 | Reset All | button | `Reset All` | | enabled, right-aligned |

### D-CONNECT-CLASSIC-AE — Always Encrypted tab
Screenshot: research/captures/D-CONNECT-CLASSIC-AE.png (local only)
`Enable Always Encrypted (column encryption)` (check box, unchecked);
`Enable secure enclaves` (check box, disabled); group `Enclave attestation` (disabled) with
`Protocol:` drop-down (`Host Guardian Service`) and `URL:` text box; link `Learn More` at the
bottom right. Phase 2 / out of scope for TSDM Phase 1.

### D-CONNECT-CLASSIC-ADDL — Additional Connection Parameters tab
Screenshot: research/captures/D-CONNECT-CLASSIC-ADDL.png (local only)
Label `Enter additional connection string parameters (will be sent in clear text):`, a large
multi-line text box (empty), and the note
`(Note: Connection string parameters override graphical selections on other panels)`.

## Object properties dialogs (common frame)

Captured on 2026-11-17 against the same server. Screenshots: research/captures/D-SRVPROPS-nn.png,
D-DBPROPS-nn.png, D-PROPS-nn.png (local only). All opened and closed with `Cancel`.

### D-FRAME — frame shared by every properties / New dialog
Classic resizable window with minimize, maximize and close buttons; default size ≈ 550×500 at
100% scaling; the window icon is the object type's icon.

```
+ <icon> <Title> ----------------------------------- [_][□][x] +
| Select a page          | [Script ▾] [? Help]                  |
|  🔧 General            |--------------------------------------|
|  🔧 <page 2>           |                                      |
|  🔧 ...                |          <page content>              |
|                        |                                      |
| Connection             |                                      |
|  Server:               |                                      |
|  DESKTOP-9OIGKR1       |                                      |
|  Connection:           |                                      |
|  DESKTOP-9OIGKR1\VMUser|                                      |
|  ⚯ View connection properties                                 |
|                        |                                      |
| Progress               |                                      |
|  (spinner) Ready       |                                      |
+------------------------+--------------------------------------+
|                                            [  OK  ] [Cancel]  |
+---------------------------------------------------------------+
```

| Part | Observed |
|------|----------|
| Title | `Server Properties - <server>`, `Database Properties - <db>`, `Table Properties - <table>` (no schema), `Login Properties - <login>`, `Job Properties - <job>`, `Login - New`, `New Database` |
| Left column | ≈ 130 px, three stacked panels with gray caption bars: `Select a page`, `Connection`, `Progress` |
| Page list | One row per page, each with the same small wrench icon; the selected page is highlighted; single click switches |
| Connection panel | `Server:` + server name; `Connection:` + login; link `View connection properties` with a connection icon |
| Progress panel | Animated circle and `Ready` |
| Toolbar | `Script` split button (icon + text + drop-down arrow) and `Help` (blue question icon). Script menu: `Script Action to New Query Window`, `Script Action to File`, `Script Action to Clipboard`, `Script Action to Job` (each with an icon); the button itself scripts to a new query window |
| Buttons | `OK` (default) and `Cancel`, bottom right. No `Apply` |
| Server Properties only | A yellow info strip at the bottom of the General page with a warning icon: `Changes to server properties and settings may affect the performance, security, and availability of this SQL Server instance. Before making any such changes, consult the product documentation.` |
| Configured / Running | Server pages Memory, Processors, Connections, Database Settings, Advanced end with two radio buttons `Configured values` (selected) / `Running values` |

### D-SRVPROPS — Server Properties pages
Pages: `General`, `Memory`, `Processors`, `Security`, `Connections`, `Database Settings`,
`Advanced`, `Permissions`.
- **General**: read-only property grid (toolbar Categorized / Alphabetical / Property Pages),
  rows `Name`, `Product`, `Operating System`, `Platform`, `Version`, `Language`, `Memory`,
  `Processors`, `Root Directory`, `Server Collation`, `Is Clustered`, `Is HADR Enabled`,
  `Is XTP Supported`, `Is LocalDB`, description pane under the grid. Values on this machine:
  `Microsoft SQL Server Standard Developer (64-bit)`, `Windows 10 Home Single Language (10.0)`,
  `Windows`, `17.0.1000.7`, `Português (Brasil)`, `16, GB` (sic), `16`, `Latin1_General_CI_AS`.
- **Memory**: group `Server memory options`: `Minimum server memory (in MB):` `0`,
  `Maximum server memory (in MB):` `2147483647` (spin boxes); group `Other memory options`:
  `Index creation memory (in KB, 0 = dynamic memory):` `0`, `Minimum memory per query (in KB):`
  `1024`.
- **Processors**: group `Enable processors` with `Automatically set processor affinity mask for
  all processors` (checked), `Automatically set I/O affinity mask for all processors` (checked),
  grid `Processor | Processor Affinity | I/O Affinity` with an `ALL` row; group `Threads`:
  `Maximum worker threads:` `0`.
- **Security**: `Server authentication` radios `Windows Authentication mode` (selected) /
  `SQL Server and Windows Authentication mode`; `Login auditing` radios `None`,
  `Failed logins only` (selected), `Successful logins only`, `Both failed and successful logins`;
  `Server proxy account`: `Enable server proxy account`, `Proxy account:`, `Password:`;
  `Options`: `Enable C2 audit tracing`, `Cross database ownership chaining`.
- **Connections**: `Maximum number of concurrent connections (0 = unlimited):` `0`;
  `Use query governor to prevent long-running queries` (+ disabled spin box);
  `Default connection options:` check list (`implicit transactions`, `cursor close on commit`,
  `ansi warnings`, `ansi padding`, `ANSI NULLS`, `arithmetic abort`, `arithmetic ignore`,
  `quoted identifier`, …); `Remote server connections`: `Allow remote connections to this
  server` (checked), `Remote query timeout (in seconds, 0 = no timeout):` `600`,
  `Require distributed transactions for server-to-server communication`.
- **Database Settings**: `Default index fill factor:` `0`; `Backup and restore` (`Wait
  indefinitely` / `Try once` / `Try for … minute(s)`, disabled), `Default backup media retention
  (in days):` `0`, `Compress backup`, `Backup checksum`; `Recovery`: `Recovery interval
  (minutes):` `0`; `Database default locations`: `Data:`, `Log:`, `Backup:` with `...` buttons.
- **Advanced**: property grid, categories `Containment`, `FILESTREAM`, `Miscellaneous`,
  `Network`, `Parallelism` (e.g. `Allow Triggers to Fire Others` True, `Max Text Replication
  Size` 65536, `Two Digit Year Cutoff` 2049, `Network Packet Size` 4096, `Remote Login Timeout`
  10, `Cost Threshold for Parallelism` 5).
- **Permissions**: `Logins or roles:` grid (`Name`, `Type`) with `Search...`; below,
  `Permissions for <selected>:` with tabs `Explicit` / `Effective` and a grid
  `Permission | Grantor | Grant | With Grant | Deny`.

### D-DBPROPS — Database Properties pages
Pages: `General`, `Files`, `Filegroups`, `Options`, `Configurations`, `Change Tracking`,
`Permissions`, `Extended Properties`, `Transaction Log Shipping`, `Query Store`.
- **General**: read-only property grid: `Backup` (`Last Database Backup` None,
  `Last Database Log Backup` None), `Database` (`Name`, `Status` Normal, `Owner`,
  `Date Created` (`16/11/2026 13:50:22`, regional format), `Size` `16,00 MB`,
  `Space Available` `2,95 MB`, `Number of Users` 5, `Memory Allocated To Memory Optimized
  Objects`, `Memory Used By Memory Optimized Objects`), `Maintenance` (`Collation`).
- **Files**: `Database name:` (read-only), `Owner:` + `...`, `Use full-text indexing` (checked,
  disabled); grid `Database files:` with columns `Logical Name`, `File Type`, `Filegroup`,
  `Size (MB)`, `Autogrowth / Maxsize` (+ `...` button), `Path`, …; rows `ROWS… PRIMARY 8
  By 64 MB, Unlimited` and `LOG Not Applicable 8 By 64 MB, Limited to 2…`; buttons `Add`,
  `Remove` (disabled).
- **Filegroups**: three grids `Rows` (Name, Files, Read-Only, Default, Autogrow All Files),
  `FILESTREAM`, `MEMORY OPTIMIZED DATA`, each with `Add Filegroup` / `Remove`.
- **Options**: `Collation:`, `Recovery model:` (`Full`), `Compatibility level:`
  (`SQL Server 2025 (170)`), `Containment type:` (`None`) drop-downs; `Other options:` property
  grid with categories `Automatic` (Auto Close False, Auto Create Incremental Statistics False,
  Auto Create Statistics True, Auto Shrink False, Auto Update Statistics True, Auto Update
  Statistics Asynchronously False), `Containment`, `Cursor`, `FILESTREAM`, `Ledger`, …
- **Configurations**: grid `Name | Value for Primary | Value for Secondary` of database-scoped
  configurations (`ACCELERATED_PLAN_FORCING`, `MAXDOP`, …).
- **Change Tracking**: property grid (`Change Tracking` False, `Retention Period`,
  `Retention Period Units`, `Auto Cleanup`).
- **Permissions**: `Server name:`, `View server permissions` link, `Database name:`,
  `Users or roles:` grid + `Search...`, `Permissions for <x>:` Explicit/Effective grid.
- **Extended Properties**: `Database:`, `Collation:`, grid `Name | Value` (`...` per value),
  `Delete`.
- **Query Store**: property grid (`Operation Mode (Actual)` Read write, `Data Flush Interval
  (Minutes)` 15, `Statistics Collection Interval` 1 Hour, `Max Plans Per Query` 200,
  `Max Size (MB)` 1000, `Query Store Capture Mode` Auto, …), two pie charts under
  `Current Disk Usage`, button `Purge Query Data`.

### D-TABLEPROPS — Table Properties
Pages: `General`, `Permissions`, `Change Tracking`, `Storage`, `Security Predicates`,
`Extended Properties`.
- **General**: read-only grid: `Current connection parameters` (`User`, `Server`, `Database`),
  `Description` (`System object`, `Created date`, `Name`, `Schema`), `Options` (`Quoted
  identifier`, `ANSI NULLs`, `Memory optimized`, `Durability` SchemaAndData, `Table temporal
  type` None), `Replication` (`Table is replicated`).
- **Storage**: read-only grid: `Compression` (`Compression type` None), `Filegroups`
  (`FILESTREAM filegroup`, `Table is partitioned`, `Text filegroup`, `Filegroup`), `General`
  (`Data space` 0,008 MB, `Vardecimal storage format is enabled`, `Index space` 0,023 MB,
  `Row count` 3).

### D-LOGINPROPS — Login Properties / D-LOGINNEW — Login - New
Pages: `General`, `Server Roles`, `User Mapping`, `Securables`, `Status`.
- **General**: `Login name:` + `Search...` (disabled when editing); radios
  `Windows authentication`, `Microsoft Entra authentication`, `SQL authentication` (all
  disabled when editing; new login default `Windows authentication`); `Password:`,
  `Confirm password:`, `Specify old password` + `Old password:`, `Enforce password policy`,
  `Enforce password expiration`, `User must change password at next login` (the three checked
  and disabled for a new Windows login); `Mapped to certificate`, `Mapped to asymmetric key`
  radios with drop-downs; `Map to Credential` check box + drop-down + `Add`; grid `Mapped
  Credentials` (`Credential`, `Provider`) + `Remove`; `Default database:` (new: `master`),
  `Default language:` (new: `<default>`).
- **Server Roles**: caption `Server role is used to grant server-wide security privileges to a
  user.`; check list `Server roles:` (fixed and `##MS_…##` roles; `public` checked).
- **User Mapping**: grid `Users mapped to this login:` (`Map`, `Database`, `User`,
  `Default Schema` + `...`); `Guest account enabled for: <db>` (disabled); check list
  `Database role membership for: <db>` (`db_accessadmin` … `public`).
- **Securables**: `Login name:`, `Securables:` grid + `Search...`, `Permissions for <x>:`
  Explicit/Effective grid.
- **Status**: `Settings`: `Permission to connect to database engine:` `Grant`/`Deny`;
  `Login:` `Enabled`/`Disabled`; `Status`: `SQL authentication:` `Login is locked out`
  (disabled).

### D-NEWDB — New Database
Pages: `General`, `Options`, `Filegroups`.
**General**: `Database name:` (empty, focused), `Owner:` `<default>` + `...`,
`Use full-text indexing` (checked, disabled); grid `Database files:` with two rows whose logical
names follow the typed name (`` and `_log` while empty): `ROWS… PRIMARY 8 By 64 MB, Unlimited`,
`LOG Not Applicable 8 By 64 MB, Unlimited`, path `C:\Program Files\…`; `Add`, `Remove`
(disabled). Initial size column header: `Initial Size (MB)`.

### D-JOBPROPS — Job Properties
Pages: `General`, `Steps`, `Schedules`, `Alerts`, `Notifications`, `Targets`.
- **General**: `Name:`, `Owner:` + `...`, `Category:` (`[Uncategorized (Local)]`) + `...`,
  `Description:` (multi-line), `Enabled` (unchecked for this job), read-only `Source:`,
  `Created:`, `Last modified:`, `Last executed:`, link `View Job History`.
- **Steps**: grid `Job step list:` (`Step`, `Name`, `Type`, `On Success`, `On Failure`);
  `Move step:` up/down buttons; `Start step:` drop-down (`1:Step 1`); buttons `New...`,
  `Insert...`, `Edit`, `Delete`.
- **Schedules**: grid `Schedule list:` (`ID`, `Name`, `Enabled`, `Description`); `New...`,
  `Pick...`, `Edit`, `Remove`.
- **Notifications**: `Actions to perform when the job completes:` `Email:`, `Page:`,
  `Write to the Windows Application event log:` (checked, `When the job fails`),
  `Automatically delete job:` (`When the job succeeds`).

## Generate Scripts wizard

### D-GENSCRIPTS — frame
Screenshots: research/captures/D-GENSCRIPTS-nn.png (local only)
Resizable window ≈ 543×508, title `Generate Scripts` with a script icon; header band with a
large scroll icon and the page title in bold; left step list (`Introduction`, `Choose Objects`,
`Set Scripting Options`, `Summary`, `Save Scripts`: visited/available steps are blue links, the
current one highlighted, unavailable ones gray); `Help` link (top right of the page area);
buttons `< Previous`, `Next >`, `Finish` (disabled until the end), `Cancel`.
Cancel closes the wizard at once, with no confirmation.

### Pages
1. **Introduction** — `Generate scripts for database objects.` / `This wizard generates a script
   of selected database objects. The scripts can be saved for later use in creating databases in
   an instance of the Database Engine.` / `There are four steps to complete this wizard:` /
   `1. Select database objects.` `2. Specify scripting options.` `3. Review your selections.`
   `4. Generate scripts, then save them.` / picture (database → script) / `To begin the script
   generation process, click Next.` / check box `Do not show this page again.`
2. **Choose Objects** — `Select the database objects to script.`; radios
   `Script entire database and all database objects` (selected) and `Select specific database
   objects`; a tree of object types with check boxes (`Tables`, `Views`, `Stored Procedures`,
   `User-Defined Functions`, `Users` here; disabled while the first radio is selected);
   `Select All` / `Deselect All` (disabled).
3. **Set Scripting Options** — `Specify how scripts should be saved.`; button `Advanced`;
   radios (none selected initially; `Next >` disabled until one is chosen):
   `Save as notebook` (+ `File name:` + `...`), `Save as script file` (`Files to generate:`
   `Single script file` / `One script file per object`; `File name:`
   `C:\Users\<user>\Documents\script.sql` + `...`; `Overwrite existing file` (checked);
   `Save as:` `Unicode text` / `ANSI text`), `Save to clipboard`, `Open in new query window`.
4. **Advanced Scripting Options** (modal, from `Advanced`) — title `Advanced Scripting
   Options`, caption `Options`, property grid (Categorized/Alphabetical) with a description pane,
   `OK` / `Cancel`. Category `General` (values as shown): `ANSI Padding` False,
   `Append to File` False, `Check for object existence` False, `Continue scripting on Error`
   False, `Convert UDDTs to Base Types` False, `Generate Script for Dependent Objects` True,
   `Include Descriptive Headers` True, `Include Scripting Parameters Header` False,
   `Include system constraint names` False, `Include unsupported statements` False,
   `Schema qualify object names.` True (sic, trailing period), `Script Bindings` False, …,
   `Script Collation` False, `Script Defaults` True, `Script DROP and CREATE`
   `Script CREATE`, `Script Extended Properties` True, `Script for Server Version`
   `SQL Server 2025`, `Script for the database engine edition` `Microsoft SQL Server Standard
   Edition`, `Script for the database engine type` `Stand-alone instance`, `Script Logins` False,
   `Script Object-Level Permissions` False, `Script Owner` False, `Script Statistics`
   `Do not script statistics`, `Script USE DATABASE` True, `Types of data to script`
   `Schema only`. Category `Table/View Options`: `Script Change Tracking` False, `Script Check
   Constraints` True, `Script Data Compression Options` True, `Script Foreign Keys` True,
   `Script Full-Text Indexes` False, `Script Indexes` True, `Script Primary Keys` True,
   `Script Triggers` False, `Script Unique Keys` True, `Script Xml Compression Options` True.
   (A few rows between `Script Bindings` and `Script Collation` were scrolled past.)
   Note: wizard defaults differ from the Options page (e.g. dependent objects True, indexes
   True here).
5. **Summary** — `Review your selections.`; tree: `Source` (`Server: …`, `Database: …`,
   `Selected Objects: Entire database and all database objects`), `Target`
   (`Destination: Save to new query window`), `Options` (`General`, `Table/View Options`,
   collapsed). `Next >` would start generation (`Save Scripts` page); the wizard was cancelled
   here.

## About

### D-ABOUT — About SQL Server Management Studio
Screenshot: research/captures/D-ABOUT.png (local only; read on screen)
Classic dialog ≈ 361×387, title `About SQL Server Management Studio`, close button only.
Product name in large text, version under it (`22.12.0`); grid `Component Name | Version`
with rows such as `SQL Server Management Studio` (`22.12.0+222.12…`), `SQL Server Management
Objects (SMO)`, `Microsoft T-SQL Parser`, `Microsoft Analysis Services Client Tools`,
`Microsoft Data SqlClient (MDS)`, `Microsoft SQL Server Data-Tier Application Framework
(DacFX)`, `Microsoft SQL Copilot Server`, … (scrolls); caption `To copy component name and
version information, click Copy Info.` + button `Copy Info`; a copyright warning paragraph;
`© 2026 Microsoft Corporation. All rights reserved.`; `OK`.

## Capture pass of 2026-11-19

Version 22.12, same machine and locale; connected to the local server, database `TSDM_Capture`.
Screenshots were not saved; facts read from the screen. The capture changed nothing except a
temporary Object Explorer filter, which was dropped by reconnecting.

### W-PROPERTIES — Properties window over a connected query editor
Toolbar: Categorized (on), Alphabetical, `…` at the right. No object drop-down with one query
connection. Rows and descriptions (exact):

| Category | Property | Value seen | Description (exact) |
|----------|----------|------------|---------------------|
| Aggregate Status | Connection failures | | The servers that could not be connected. |
| | Elapsed time | | The amount of time it took for the command to execute and process results from all servers. |
| | Finish time | | The date and time when the last result was returned. |
| | Name | server name | The name of the connection. |
| | Rows returned | 0 | The total number of rows that are returned from all servers. |
| | Start time | | The date and time when the command was started. |
| | State | Open | The state of the connection. |
| Connection | Connection name | `<server> (<login>)` | The list of individual server connections. To see detailed status information, select a connection in the list. |
| Connection Details | Connection elapsed time | | The amount of time it took to execute the command and process results for the selected connection. |
| | Connection encryption | Encrypted | The encryption status of the selected connection. |
| | Connection finish time | | The date and time when results were returned for the selected connection. |
| | Connection rows returned | 0 | The number of rows that are returned by the selected connection. |
| | Connection start time | | The date and time when the command was started for the selected connection. |
| | Connection state | Open | The state of the selected connection. |
| | Display name | server name | The display name for the selected connection. |
| | Login name | `<domain>\<user>` | The name of the login for the selected connection. |
| | Server name | server name | The name of the server for the selected connection. |
| | Server version | 17.0.1000 | The version number of the instance of SQL Server for the selected connection. |
| | Session Tracing ID | | The Tracing ID for the current session (Microsoft Azure SQL Database only). |
| | SPID | 58 | The SQL process identifier for the selected connection. |
| | TDS protocol version | 0x74000004 | TDS protocol version, in hexadecimal format |

### W-OED — Object Explorer Details (F7)
Toolbar tooltips, left to right: `Back`, `Forward` (text buttons), `Up (Alt+Up Arrow)`,
`Synchronize (Alt+Down Arrow)`, `Filter`, `Refresh (F5)`, `Group by schema`, `Show Policy Health
State for all nodes`, then a `Search` box, a drop-down arrow and `…`. Under the toolbar a yellow
path bar shows `<server> (SQL Server <version> - <login>)\Databases\<db>\Tables`, with
` - Loading items ...`, a progress bar and `Stop` while loading.

Search (scope = selected database): while running, the bar reads `Searching for '<text>' in
database '<db>' ...` and results appear as they are found; at the end `Search for '<text>' in
database '<db>' has been completed. <n> matches found.` Result columns: `Name`, `Type`, `Schema`,
`Path`. Type values seen: `Table`, `View`, `StoredProcedure`, `UserDefinedFunction`, `Index`
(Schema blank for indexes). Path values start with `SQLSERVER:\SQL\<machine>…`. `Customer` matched
only the table named exactly `Customer`; `%Customer%` matched 7 objects. The bottom pane shows
`Search Results` and `<n> Items`, also with one row selected. Double-clicking a result did not
change the tree or the list.

### D-FILTER-TABLES — Filter Settings, Tables folder
Rows, default operator, operator list, value editor:

| Property | Default | Operators | Value |
|----------|---------|-----------|-------|
| Name | Contains | Equals, Contains, Does not contain | text |
| Schema | Contains | Equals, Contains, Does not contain | text |
| Owner | Equals | Equals, Does not equal | text |
| Durability Type | Equals | Equals, Does not equal | list: (blank), SchemaOnly, SchemaAndData |
| Is Memory Optimized | Equals | Equals | list: (blank), False, True |
| Creation Date | Equals | Equals, Less than, Less than or equal, Greater than, Greater than or equal, Between, Not between | date |

Descriptions (exact): Name `Include or exclude objects based on the name or part of a name.` ·
Schema `Include or exclude objects based on the schema or part of a schema name.` · Owner
`Include or exclude objects based on the owner name.` · Durability Type `Include or exclude
objects based on the durability type.` · Is Memory Optimized `Include or exclude objects based on
whether the object is memory optimized.` · Creation Date `Select or type a creation date to
include or exclude objects created at any time on that date, or enter a starting and ending date
to include or exclude objects created in that inclusive date range.`

After OK with Name contains `Cust`, the node read `Tables (filtered) (expanding...)` for about
20 s, then `Tables (filtered)` with only `dbo.Customer` plus the fixed subfolders (System Tables,
FileTables, External Tables, Graph Tables, Dropped Ledger Tables). After disconnecting and
reconnecting Object Explorer the node read `Tables` again: the filter was gone.

### D-OPTIONS-LEGACY — pages still in the legacy Options dialog
The unified Options page lists unmigrated pages as links under the text `These settings haven't
been migrated yet. Links will open in the legacy Options dialog.` Seen: Environment ▸ Keyboard ▸
`Keyboard`, and Text Editor ▸ `Editor Tab and Status Bar`. The link opens a modal `Options`
dialog (title bar `?` and `X`, `Search Options (Ctrl+E)` box) whose tree holds only Environment
(Import and Export Settings, Keyboard), Projects and Solutions, Text Editor (File Extension,
Editor Tab and Status Bar), Azure Services, Designers; buttons `OK`, `Cancel`.

Keyboard page: `Apply the following additional keyboard mapping scheme:` [(Default) ▾] [Reset];
`Show commands containing:` text box; command list (`Add.To.Chat`, `AddQuickFile`,
`Build.BatchBuild`, …); `Shortcuts for selected command:` [▾] [Remove]; `Use new shortcut in:`
[Global ▾]; `Press shortcut keys:` text box [Assign]; `Shortcut currently used by:` [▾].

Editor Tab and Status Bar page: a property grid.
- Misc: `IntellisensePreviewModeEnabled` True.
- Status Bar Content: `Display execution time` Elapsed, `Include database name` True, `Include
  login name` True, `Include row count` True, `Include selected row and column` True, `Include
  server name` True.
- Status Bar Layout and Colors: `Group connections` Pink (swatch), `Single server connections`
  Khaki (swatch), `Status bar location` Bottom.
- Tab Text: `Include database name` True, `Include file name` True, `Include login name` True,
  `Include server name` True.

### W-TEMPLATES — Template Browser (View ▸ Template Explorer, Ctrl+Alt+T)
Tool window titled `Template Browser`, docked right. Toolbar: one server-type button (engine) and
`…`. Tree root `SQL Server Templates`, folders: Aggregate, Assembly, Audit, Azure SQL Database,
Backup, Certificate, Change Data Capture, Change Tracking, Credential, Database, Database Role,
Database Trigger, Default, Earlier Versions, Endpoint, Event Notification, Extended Property,
External Data Source, External File Format, External Model, Full-text, Function, Index, Linked
Server, Login, Partition Function, Partition Scheme, Recursive Queries, Resource Governor,
Restore, Rule, Security Policy, Server Role, Server Trigger, Service Broker, SQL Trace,
Statistics, Stored Procedure, Synonym, Table, Trigger, User, User-defined Data Type,
User-defined Table Type, User-defined Type, View, XML Schema Collections. Lower pane heading
`Recently Used Templates` (empty).
