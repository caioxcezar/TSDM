# Reference captures: context menus

Facts transcribed from the running reference app, version 22.12 (build 22.12.12405.243), English
(United States) UI, on 2026-11-16, connected to a local SQL Server 2025 (17.0) Developer
instance with Windows authentication (sysadmin). Screenshots are local only
(`research/captures/`, not committed).

Object Explorer context menus are classic menus without icons and without shortcut text.
`▶` = opens a submenu. No access-key underlines were visible (menus opened with the mouse).

Test objects used: database `TSDM_Capture` with tables `dbo.Customer`, `dbo.Order`, view
`dbo.vCustomerOrders`, procedure `dbo.GetCustomerOrders`, scalar function `dbo.fnCustomerTotal`,
inline table-valued function `dbo.fnOrdersSince`, trigger `TR_Order_Insert`, index
`IX_Order_CustomerId`; login `tsdm_capture_login`; job `TSDM capture job`.

## Object Explorer

Root nodes under the server node, in order: `Databases`, `Security`, `Server Objects`,
`Replication`, `Always On High Availability`, `Management`, `Integration Services Catalogs`,
`SQL Server Agent`, `XEvent Profiler`.
Server node text: `DESKTOP-9OIGKR1 (SQL Server 17.0.1000.7 - DESKTOP-9OIGKR1\VMUser)`
(format `<server> (SQL Server <version> - <login>)`).

### C-SERVER — server node
Screenshot: research/captures/C-SERVER.png (local only)
| # | Label (exact) | Submenu | State | Notes |
|---|---------------|---------|-------|-------|
| 1 | Connect... | | enabled | |
| 2 | Disconnect | | enabled | |
| 3 | Register... | | enabled | |
| — | separator | | | |
| 4 | New Query | | enabled | |
| — | separator | | | |
| 5 | Activity Monitor | | enabled | |
| — | separator | | | |
| 6 | Start | | disabled | service is running |
| 7 | Stop | | enabled | |
| 8 | Pause | | enabled | |
| 9 | Resume | | disabled | |
| 10 | Restart | | enabled | |
| — | separator | | | |
| 11 | Migrate SQL Server | | enabled | |
| — | separator | | | |
| 12 | Policies | ▶ C-SERVER-POLICIES | enabled | |
| 13 | Facets | | enabled | |
| — | separator | | | |
| 14 | Start PowerShell | | enabled | |
| — | separator | | | |
| 15 | Reports | ▶ C-SERVER-REPORTS | enabled | |
| — | separator | | | |
| 16 | Refresh | | enabled | |
| 17 | Properties | | enabled | |

### C-SERVER-POLICIES — server ▸ Policies
Screenshot: research/captures/C-SERVER-POLICIES.png (local only)
| # | Label (exact) | State |
|---|---------------|-------|
| 1 | View | enabled |
| 2 | Evaluate... | enabled |
| 3 | Delete Health States | enabled |

### C-SERVER-REPORTS — server ▸ Reports
Screenshot: research/captures/C-SERVER-REPORTS.png (local only)
| # | Label (exact) | Submenu | State |
|---|---------------|---------|-------|
| 1 | Standard Reports | ▶ C-SERVER-REPORTS-STD | enabled |
| — | separator | | |
| 2 | Custom Reports... | | enabled |

### C-SERVER-REPORTS-STD — server ▸ Reports ▸ Standard Reports
Screenshot: research/captures/C-SERVER-REPORTS-STD.png (local only). No separators.
1. Performance Dashboard
2. Server Dashboard
3. Configuration Changes History
4. Schema Changes History
5. Scheduler Health
6. Memory Consumption
7. Activity - All Blocking Transactions
8. Activity - All Cursors
9. Activity - Top Cursors
10. Activity - All Sessions
11. Activity - Top Sessions
12. Activity - Dormant Sessions
13. Activity - Top Connections
14. Top Transactions by Age
15. Top Transactions by Blocked Transactions Count
16. Top Transactions by Locks Count
17. Performance - Batch Execution Statistics
18. Performance - Object Execution Statistics
19. Performance - Top Queries by Average CPU Time
20. Performance - Top Queries by Average IO
21. Performance - Top Queries by Total CPU Time
22. Performance - Top Queries by Total IO
23. Service Broker Statistics
24. Transaction Log Shipping Status

(The list reached the bottom edge of the screen; item 24 is the last one visible.)

### C-DATABASES — Databases folder
Screenshot: research/captures/C-DATABASES.png (local only)
| # | Label (exact) | Submenu | State |
|---|---------------|---------|-------|
| 1 | New Database... | | enabled |
| — | separator | | |
| 2 | Attach... | | enabled |
| 3 | Restore Database... | | enabled |
| 4 | Restore Files and Filegroups... | | enabled |
| — | separator | | |
| 5 | Filter | ▶ (see C-TABLES-FILTER for the common Filter submenu) | enabled |
| — | separator | | |
| 6 | Deploy Data-tier Application... | | enabled |
| 7 | Import Data-tier Application... | | enabled |
| — | separator | | |
| 8 | Start PowerShell | | enabled |
| — | separator | | |
| 9 | Reports | ▶ | enabled |
| — | separator | | |
| 10 | Refresh | | enabled |

While a folder loads, its text shows a suffix: `Databases (expanding...)`.
Children of Databases: `System Databases`, `Database Snapshots`, then user databases.

### C-SYSDATABASES — System Databases folder
Screenshot: research/captures/C-SYSDATABASES.png (local only)
| # | Label (exact) | Submenu | State |
|---|---------------|---------|-------|
| 1 | Restore Database... | | enabled |
| 2 | Restore Files and Filegroups... | | enabled |
| — | separator | | |
| 3 | Reports | ▶ | enabled |
| — | separator | | |
| 4 | Refresh | | enabled |

### C-SNAPSHOTS — Database Snapshots folder
Screenshot: research/captures/C-SNAPSHOTS.png (local only)
| # | Label (exact) | Submenu | State |
|---|---------------|---------|-------|
| 1 | Reports | ▶ | enabled |
| — | separator | | |
| 2 | Refresh | | enabled |

### C-DATABASE — user database (`TSDM_Capture`)
Screenshot: research/captures/C-DATABASE.png (local only)
| # | Label (exact) | Submenu | State |
|---|---------------|---------|-------|
| 1 | New Database... | | enabled |
| 2 | New Query | | enabled |
| 3 | Script Database as | ▶ C-DATABASE-SCRIPT | enabled |
| — | separator | | |
| 4 | Tasks | ▶ C-DATABASE-TASKS | enabled |
| — | separator | | |
| 5 | Policies | ▶ C-DATABASE-POLICIES | enabled |
| 6 | Facets | | enabled |
| — | separator | | |
| 7 | Start PowerShell | | enabled |
| — | separator | | |
| 8 | Azure SQL Managed Instance link | ▶ C-DATABASE-MILINK | enabled |
| — | separator | | |
| 9 | Reports | ▶ C-DATABASE-REPORTS | enabled |
| — | separator | | |
| 10 | Rename | | enabled |
| 11 | Delete | | enabled |
| — | separator | | |
| 12 | Refresh | | enabled |
| 13 | Properties | | enabled |

Children of a user database, in order: `Database Diagrams`, `Tables`, `Views`,
`External Resources`, `Synonyms`, `Programmability`, `Query Store`, `Service Broker`, `Storage`,
`Security`.

### C-DATABASE-SCRIPT — database ▸ Script Database as
Screenshot: research/captures/C-DATABASE-SCRIPT.png (local only)
| # | Label (exact) | Submenu | State |
|---|---------------|---------|-------|
| 1 | CREATE To | ▶ C-DATABASE-SCRIPT-CREATE | enabled |
| 2 | ALTER To | | disabled |
| 3 | CREATE OR ALTER To | | disabled |
| 4 | DROP To | ▶ same four targets | enabled |
| 5 | DROP And CREATE To | ▶ | enabled |
| — | separator | | |
| 6 | SELECT To | | disabled |
| 7 | INSERT To | | disabled |
| 8 | UPDATE To | | disabled |
| 9 | DELETE To | | disabled |
| — | separator | | |
| 10 | EXECUTE To | | disabled |

All ten rows are always listed; rows that do not apply to the object type are disabled.

### C-DATABASE-SCRIPT-CREATE — Script … as ▸ CREATE To (same list under DROP To: C-DATABASE-SCRIPT-DROP)
Screenshot: research/captures/C-DATABASE-SCRIPT-CREATE.png, C-DATABASE-SCRIPT-DROP.png (local only)
This is the only Object Explorer submenu with icons.
| # | Label (exact) | State | Notes |
|---|---------------|-------|-------|
| 1 | New Query Editor Window | enabled | icon: window |
| — | separator | | |
| 2 | File ... | enabled | icon: disk; there is a space before the ellipsis |
| 3 | Clipboard | enabled | icon: clipboard |
| 4 | Agent Job ... | enabled | icon: job; space before the ellipsis |

### C-DATABASE-TASKS — database ▸ Tasks
Screenshot: research/captures/C-DATABASE-TASKS.png (local only)
| # | Label (exact) | Submenu | State |
|---|---------------|---------|-------|
| 1 | Detach... | | enabled |
| — | separator | | |
| 2 | Take Offline | | enabled |
| 3 | Bring Online | | disabled |
| — | separator | | |
| 4 | Always Encrypted Wizard... | | enabled |
| — | separator | | |
| 5 | Data Discovery and Classification | ▶ C-DATABASE-TASKS-DDC | enabled |
| — | separator | | |
| 6 | Shrink | ▶ `Database`, `Files` | enabled |
| — | separator | | |
| 7 | Back Up... | | enabled |
| 8 | Restore | ▶ C-DATABASE-TASKS-RESTORE | enabled |
| — | separator | | |
| 9 | Mirror... | | enabled |
| 10 | Launch Database Mirroring Monitor... | | enabled |
| 11 | Ship Transaction Logs... | | enabled |
| — | separator | | |
| 12 | Generate Scripts... | | enabled |
| 13 | Generate In-Memory OLTP Migration Checklists | | enabled |
| — | separator | | |
| 14 | Extract Data-tier Application... | | enabled |
| 15 | Deploy Database to Microsoft Azure SQL Database... | | enabled |
| 16 | Export Data-tier Application... | | enabled |
| 17 | Register as Data-tier Application... | | enabled |
| 18 | Upgrade Data-tier Application... | | enabled |
| 19 | Delete Data-tier Application... | | disabled |
| — | separator | | |
| 20 | Schema Compare | | enabled |
| 21 | Create Project from Database... | | enabled |
| — | separator | | |
| 22 | Import Flat File... | | enabled |
| 23 | Import Data... | | enabled |
| 24 | Export Data... | | enabled |
| 25 | Copy Database... | | enabled |
| — | separator | | |
| 26 | Manage Database Encryption... | | enabled |
| — | separator | | |
| 27 | Database Upgrade | ▶ `New Database Upgrade Session`, `Monitor Sessions` | enabled |

### C-DATABASE-TASKS-DDC — Tasks ▸ Data Discovery and Classification
Screenshot: research/captures/C-DATABASE-TASKS-DDC.png (local only)
1. Classify Data...
2. Script Data Classifications as ▶
3. Generate Report...
4. Set Microsoft Information Protection Policy...
5. Set Information Protection Policy File...
6. Export Information Protection Policy...
7. Reset Information Protection Policy to Default

### C-DATABASE-TASKS-RESTORE — Tasks ▸ Restore
Screenshot: research/captures/C-DATABASE-TASKS-RESTORE.png (local only)
| # | Label (exact) | State |
|---|---------------|-------|
| 1 | Database... | enabled |
| 2 | Files and Filegroups... | enabled |
| 3 | Transaction Log... | disabled (database never backed up) |
| 4 | Page... | enabled |

Tasks ▸ Shrink (C-DATABASE-TASKS-SHRINK): `Database`, `Files` (no ellipsis).
Tasks ▸ Database Upgrade (C-DATABASE-TASKS-UPGRADE): `New Database Upgrade Session`, `Monitor Sessions`.

### C-DATABASE-POLICIES — database ▸ Policies
Screenshot: research/captures/C-DATABASE-POLICIES.png (local only)
`View`, `Categories`, `Evaluate...`, `Delete Health States`.

### C-DATABASE-MILINK — database ▸ Azure SQL Managed Instance link
Screenshot: research/captures/C-DATABASE-MILINK.png (local only)
`New...`, `Failover...`, `Test connection...`, `Properties`, separator, `Add Database...`,
`Remove Database...`, separator, `Delete...`.

### C-DATABASE-REPORTS — database ▸ Reports
Screenshot: research/captures/C-DATABASE-REPORTS.png (local only)
`Standard Reports ▶`, separator, `Custom Reports...`.

### C-DATABASE-REPORTS-STD — database ▸ Reports ▸ Standard Reports
Screenshot: research/captures/C-DATABASE-REPORTS-STD.png (local only). No separators.
1. Disk Usage
2. Data Classification
3. Disk Usage by Top Tables
4. Disk Usage by Table
5. Disk Usage by Partition
6. Backup and Restore Events
7. All Transactions
8. All Blocking Transactions
9. Top Transactions by Age
10. Top Transactions by Blocked Transactions Count
11. Top Transactions by Locks Count
12. Resource Locking Statistics by Objects
13. Object Execution Statistics
14. Database Consistency History
15. Memory Usage By Memory Optimized Objects
16. Transaction Performance Analysis Overview
17. Index Usage Statistics
18. Index Physical Statistics
19. Schema Changes History
20. User Statistics

### C-TABLES — Tables folder
Screenshot: research/captures/C-TABLES.png (local only)
| # | Label (exact) | Submenu | State |
|---|---------------|---------|-------|
| 1 | New | ▶ C-TABLES-NEW | enabled |
| — | separator | | |
| 2 | Filter | ▶ C-TABLES-FILTER | enabled |
| — | separator | | |
| 3 | Start PowerShell | | enabled |
| — | separator | | |
| 4 | Reports | ▶ `Custom Reports...` only | enabled |
| — | separator | | |
| 5 | Refresh | | enabled |

Children of Tables, in order: `System Tables`, `FileTables`, `External Tables`, `Graph Tables`,
user tables as `<schema>.<name>` (`dbo.Customer`, `dbo.Order`), `Dropped Ledger Tables`.
While loading, the folder reads `Tables (expanding...)` and the Object Explorer toolbar's Stop
button is enabled (red square).

### C-TABLES-NEW — Tables ▸ New
Screenshot: research/captures/C-TABLES-NEW.png, C-TABLES-NEW-TEMPORAL.png, C-TABLES-NEW-LEDGER.png, C-TABLES-NEW-GRAPH.png (local only)
| # | Label (exact) | Submenu | State |
|---|---------------|---------|-------|
| 1 | Table... | | enabled |
| 2 | Memory Optimized Table... | | enabled |
| 3 | Temporal Table | ▶ `System-Versioned Table...` | enabled |
| 4 | Ledger Table | ▶ `Updatable Ledger Table...`, `Append-Only Ledger Table...` | enabled |
| 5 | Graph Table | ▶ `Node Table...`, `Edge Table...` | enabled |
| 6 | External Table... | | enabled |
| 7 | File Table... | | enabled |

### C-TABLES-FILTER — Filter submenu (same on every filterable folder)
Screenshot: research/captures/C-TABLES-FILTER.png (local only)
| # | Label (exact) | State | Notes |
|---|---------------|-------|-------|
| 1 | Remove Filter | disabled | enabled only when a filter is applied |
| 2 | Filter Settings | enabled | no ellipsis |

### C-TABLE — user table (`dbo.Customer`)
Screenshot: research/captures/C-TABLE.png (local only)
| # | Label (exact) | Submenu | State |
|---|---------------|---------|-------|
| 1 | New Table... | | enabled |
| 2 | Design | | enabled |
| 3 | Select Top 1000 Rows | | enabled |
| 4 | Edit Top 200 Rows | | enabled |
| 5 | Script Table as | ▶ C-TABLE-SCRIPT | enabled |
| 6 | View Dependencies | | enabled |
| 7 | Memory Optimization Advisor | | enabled |
| — | separator | | |
| 8 | Always Encrypted Wizard... | | enabled |
| — | separator | | |
| 9 | Full-Text index | ▶ | disabled (no full-text catalog) |
| — | separator | | |
| 10 | Storage | ▶ C-TABLE-STORAGE | enabled |
| — | separator | | |
| 11 | Policies | ▶ `View`, `Evaluate...`, `Delete Health States` | enabled |
| 12 | Facets | | enabled |
| — | separator | | |
| 13 | Start PowerShell | | enabled |
| — | separator | | |
| 14 | Reports | ▶ `Custom Reports...` only | enabled |
| — | separator | | |
| 15 | Rename | | enabled |
| 16 | Delete | | enabled |
| — | separator | | |
| 17 | Refresh | | enabled |
| 18 | Properties | | enabled |

The numbers in rows 3 and 4 come from the Options page SQL Server Object Explorer ▸ Commands.
Children of a table, in order: `Columns`, `Keys`, `Constraints`, `Triggers`, `Indexes`, `Statistics`.

### C-TABLE-SCRIPT — table ▸ Script Table as
Screenshot: research/captures/C-TABLE-SCRIPT.png (local only)
| # | Label (exact) | Submenu | State |
|---|---------------|---------|-------|
| 1 | CREATE To | ▶ | enabled |
| 2 | ALTER To | | disabled |
| 3 | CREATE OR ALTER To | | disabled |
| 4 | DROP To | ▶ | enabled |
| 5 | DROP And CREATE To | ▶ | enabled |
| — | separator | | |
| 6 | SELECT To | ▶ | enabled |
| 7 | INSERT To | ▶ | enabled |
| 8 | UPDATE To | ▶ | enabled |
| 9 | DELETE To | ▶ | enabled |
| — | separator | | |
| 10 | EXECUTE To | | disabled |

### C-TABLE-STORAGE — table ▸ Storage
Screenshot: research/captures/C-TABLE-STORAGE.png (local only)
| # | Label (exact) | State |
|---|---------------|-------|
| 1 | Create Partition... | enabled |
| 2 | Manage Partition... | disabled (table not partitioned) |
| 3 | Manage Compression... | enabled |

### C-COLUMNS, C-KEYS, C-CONSTRAINTS, C-TRIGGERS, C-INDEXES, C-STATISTICS — folders under a table
Screenshots: research/captures/C-COLUMNS.png … C-STATISTICS.png (local only).
In each, `Reports ▶` holds only `Custom Reports...`.

| Folder | Items in order (— = separator) |
|--------|--------------------------------|
| Columns | `New Column...` — `Start PowerShell` — `Reports ▶` — `Refresh` |
| Keys | `New Foreign Key...` — `Reports ▶` — `Refresh` |
| Constraints | `New Constraint...` — `Reports ▶` — `Refresh` |
| Triggers | `New Trigger...` — `Start PowerShell` — `Reports ▶` — `Refresh` |
| Indexes | `New Index ▶`, `Rebuild All`, `Reorganize All`, `Disable All` — `Filter ▶` — `Start PowerShell` — `Reports ▶` — `Refresh` |
| Statistics | `New Statistics...` — `Start PowerShell` — `Reports ▶` — `Refresh` |

### OE-TREE-TABLE-EXPANDED, OE-TREE-ORDER-EXPANDED — node text under a table
Screenshots: research/captures/OE-TREE-TABLE-EXPANDED.png, OE-TREE-ORDER-EXPANDED.png (local only)

Column nodes, format `<name> (<flags, ><type>, <null|not null>)`:
- `CustomerId (PK, int, not null)` — key icon
- `CustomerId (FK, int, not null)` — on `dbo.Order`, gray key icon
- `Name (nvarchar(100), not null)`
- `Email (varchar(200), null)`
- `Notes (nvarchar(max), null)`
- `Profile (XML(.), null)`
- `Photo (varbinary(max), null)`
- `Balance (money, not null)`
- `Rate (decimal(9,4), null)`
- `CreatedAt (datetime2(7), not null)`
- `BirthDate (date, null)`
- `IsActive (bit, not null)`
- `RowGuid (uniqueidentifier, not null)`
- `Status (char(1), not null)`

Columns are listed in ordinal order. Keys: bare names (`PK_Customer`, `UQ_Customer_Email`,
`FK_Order_Customer`), each kind with its own icon. Constraints: bare names
(`CK_Customer_Balance`, `DF_Customer_Balance`), check and default with different icons.
Triggers: bare name (`TR_Order_Insert`). Indexes, format `<name> (<properties>)`, sorted by
name: `PK_Customer (Clustered)`, `UQ_Customer_Email (Unique, Non-Clustered)`,
`IX_Order_CustomerId (Non-Unique, Non-Clustered)`, `PK_Order (Clustered)`. Statistics: bare
names. An empty folder (Triggers on `dbo.Customer`) shows no expand box after it was opened.

In the menus below a **bold** label is the default (double-click) action.

### C-COLUMN — column (same for a PK column: C-COLUMN-PK)
Screenshot: research/captures/C-COLUMN.png, C-COLUMN-PK.png (local only)
`New Column...`, `Modify` — `Always Encrypted Wizard...` — `Start PowerShell` — `Reports ▶` —
`Rename`, `Delete` — `Refresh`, **`Properties`**

### C-KEY-PK — primary key
Screenshot: research/captures/C-KEY-PK.png (local only)
`Script Key as ▶`, **`Modify`** — `Reports ▶` — `Rename`, `Delete` — `Refresh`

### C-KEY-UQ — unique key
Screenshot: research/captures/C-KEY-UQ.png (local only)
`Script Constraint as ▶`, **`Modify`** — `Reports ▶` — `Rename`, `Delete` — `Refresh`

### C-KEY-FK — foreign key
Screenshot: research/captures/C-KEY-FK.png (local only)
`New Foreign Key...`, `Script Key as ▶`, **`Modify`** — `Reports ▶` — `Rename`, `Delete` — `Refresh`

### C-CONSTRAINT-CK — check constraint
Screenshot: research/captures/C-CONSTRAINT-CK.png (local only)
`New Constraint...`, `Script Constraint as ▶`, **`Modify`** — `Reports ▶` — `Rename`, `Delete` — `Refresh`

### C-CONSTRAINT-DF — default constraint
Screenshot: research/captures/C-CONSTRAINT-DF.png (local only)
`Script Constraint as ▶` — `Reports ▶` — `Rename`, `Delete` — `Refresh` (no Modify, no bold item)

### C-INDEX-PK, C-INDEX-UQ, C-INDEX-NC — index
Screenshots: research/captures/C-INDEX-PK.png, C-INDEX-UQ.png, C-INDEX-NC.png (local only)
| # | Label (exact) | Submenu | State | Notes |
|---|---------------|---------|-------|-------|
| 1 | New Index | ▶ C-INDEX-NEW | enabled | |
| 2 | Script Index as | ▶ | enabled | |
| 3 | Rebuild | | enabled | |
| 4 | Reorganize | | enabled | |
| 5 | Disable | | enabled | |
| 6 | Recreate as Columnstore | | disabled | present only on the clustered index |
| — | separator | | | |
| 7 | Policies | ▶ | enabled | |
| 8 | Facets | | enabled | |
| — | separator | | | |
| 9 | Start PowerShell | | enabled | |
| — | separator | | | |
| 10 | Reports | ▶ | enabled | |
| — | separator | | | |
| 11 | Rename | | enabled | |
| 12 | Delete | | enabled | |
| — | separator | | | |
| 13 | Refresh | | enabled | |
| 14 | **Properties** | | enabled | bold |

### C-INDEX-NEW — New Index submenu (index node and Indexes folder)
Screenshot: research/captures/C-INDEX-NEW.png (local only). Table already has a clustered index.
| # | Label (exact) | State |
|---|---------------|-------|
| 1 | Clustered Index... | disabled |
| 2 | Non-Clustered Index... | enabled |
| 3 | Primary XML Index... | enabled |
| 4 | Secondary XML Index... | disabled |
| 5 | Spatial Index... | disabled |
| 6 | Clustered Columnstore Index... | enabled |
| 7 | Non-Clustered Columnstore Index... | enabled |
| 8 | Vector Index... | enabled |
| 9 | JSON Index... | enabled |

### C-STATISTIC — statistics object
Screenshot: research/captures/C-STATISTIC.png (local only)
`New Statistics...`, `Script Statistic as ▶` (disabled) — `Policies ▶`, `Facets` —
`Start PowerShell` — `Reports ▶` — `Delete` (disabled for an index statistic) — `Refresh`,
**`Properties`**

### C-TRIGGER — DML trigger
Screenshot: research/captures/C-TRIGGER.png (local only)
| # | Label (exact) | Submenu | State |
|---|---------------|---------|-------|
| 1 | New Trigger... | | enabled |
| 2 | **Modify** | | enabled |
| 3 | Script Trigger as | ▶ | enabled |
| 4 | View Dependencies | | enabled |
| 5 | Enable | | disabled (trigger is enabled) |
| 6 | Disable | | enabled |
| — | separator | | |
| 7 | Policies | ▶ | enabled |
| 8 | Facets | | enabled |
| — | separator | | |
| 9 | Start PowerShell | | enabled |
| — | separator | | |
| 10 | Reports | ▶ | enabled |
| — | separator | | |
| 11 | Delete | | enabled |
| — | separator | | |
| 12 | Refresh | | enabled |

### C-VIEWS — Views folder
Screenshot: research/captures/C-VIEWS.png (local only)
`New View...` — `Filter ▶` — `Start PowerShell` — `Reports ▶` — `Refresh`
Children: `System Views`, user views (`dbo.vCustomerOrders`), `Dropped Ledger Views`.

### C-VIEW — user view
Screenshot: research/captures/C-VIEW.png (local only)
| # | Label (exact) | Submenu | State |
|---|---------------|---------|-------|
| 1 | New View... | | enabled |
| 2 | Design | | enabled |
| 3 | Select Top 1000 Rows | | enabled |
| 4 | Edit Top 200 Rows | | enabled |
| 5 | Script View as | ▶ C-VIEW-SCRIPT | enabled |
| 6 | View Dependencies | | enabled |
| — | separator | | |
| 7 | Full-Text index | ▶ | disabled |
| — | separator | | |
| 8 | Policies | ▶ | enabled |
| 9 | Facets | | enabled |
| — | separator | | |
| 10 | Start PowerShell | | enabled |
| — | separator | | |
| 11 | Reports | ▶ | enabled |
| — | separator | | |
| 12 | Rename | | enabled |
| 13 | Delete | | enabled |
| — | separator | | |
| 14 | Refresh | | enabled |
| 15 | Properties | | enabled |

### C-VIEW-SCRIPT — view ▸ Script View as
Screenshot: research/captures/C-VIEW-SCRIPT.png (local only)
Enabled with submenu: `CREATE To`, `ALTER To`, `CREATE OR ALTER To`, `DROP To`,
`DROP And CREATE To` — `SELECT To`, `INSERT To`, `UPDATE To`, `DELETE To`. Disabled: `EXECUTE To`.

Children of Programmability, in order: `Stored Procedures`, `Functions`, `Database Triggers`,
`Assemblies`, `Types`, `Rules`, `Defaults`, `Plan Guides`, `Sequences`.

### C-PROGRAMMABILITY — Programmability folder
Screenshot: research/captures/C-PROGRAMMABILITY.png (local only)
`Reports ▶` — `Refresh`

### C-PROCS — Stored Procedures folder
Screenshot: research/captures/C-PROCS.png, C-PROCS-NEW.png (local only)
`New ▶` — `Filter ▶` — `Start PowerShell` — `Reports ▶` — `Refresh`
New ▶: `Stored Procedure...`, `Natively Compiled Stored Procedure...`
Children: `System Stored Procedures`, then user procedures (`dbo.GetCustomerOrders`).

### C-PROC — stored procedure
Screenshot: research/captures/C-PROC.png (local only)
| # | Label (exact) | Submenu | State |
|---|---------------|---------|-------|
| 1 | New Stored Procedure... | | enabled |
| 2 | Modify | | enabled |
| 3 | Execute Stored Procedure... | | enabled |
| 4 | Script Stored Procedure as | ▶ C-PROC-SCRIPT | enabled |
| 5 | View Dependencies | | enabled |
| 6 | Native Compilation Advisor | | enabled |
| — | separator | | |
| 7 | Policies | ▶ | enabled |
| 8 | Facets | | enabled |
| — | separator | | |
| 9 | Start PowerShell | | enabled |
| — | separator | | |
| 10 | Reports | ▶ | enabled |
| — | separator | | |
| 11 | Rename | | enabled |
| 12 | Delete | | enabled |
| — | separator | | |
| 13 | Refresh | | enabled |
| 14 | Properties | | enabled |

### C-PROC-SCRIPT — procedure ▸ Script Stored Procedure as
Screenshot: research/captures/C-PROC-SCRIPT.png (local only)
Enabled with submenu: `CREATE To`, `ALTER To`, `CREATE OR ALTER To`, `DROP To`,
`DROP And CREATE To`, `EXECUTE To`. Disabled: `SELECT To`, `INSERT To`, `UPDATE To`, `DELETE To`.

Procedure node children: a `Parameters` folder containing, in declaration order:
- `@CustomerId (int, Input, No default)`
- `@From (datetime, Input, Default)`
- `@Count (int, Input/Output, No default)`
- `Returns integer` (last row, different icon)

Format: `<@name> (<type>, <Input|Input/Output>, <Default|No default>)`.

### C-FUNCTIONS — Functions folder
Screenshot: research/captures/C-FUNCTIONS.png, C-FUNCTIONS-NEW.png (local only)
`New ▶` — `Start PowerShell` — `Reports ▶` — `Refresh` (no Filter here)
New ▶: `Inline Table-valued Function...`, `Multi-statement Table-valued Function...`,
`Scalar-valued Function...`
Children: `Table-valued Functions`, `Scalar-valued Functions`, `Aggregate Functions`,
`System Functions`.

### C-TVFS — Table-valued Functions folder
Screenshot: research/captures/C-TVFS.png (local only)
`New Inline Table-valued Function...`, `New Multi-statement Table-valued Function...`,
`Filter ▶` — `Start PowerShell` — `Reports ▶` — `Refresh`

### C-TVF — table-valued function
Screenshot: research/captures/C-TVF.png (local only)
`New Inline Table-valued Function...`, `New Multi-statement Table-valued Function...`,
`Modify`, `Script Function as ▶`, `View Dependencies` — `Policies ▶`, `Facets` —
`Start PowerShell` — `Reports ▶` — `Rename`, `Delete` — `Refresh`, `Properties`

### C-SCALARS — Scalar-valued Functions folder
Screenshot: research/captures/C-SCALARS.png (local only)
`New Scalar-valued Function...`, `Filter ▶` — `Start PowerShell` — `Reports ▶` — `Refresh`

### C-SCALAR — scalar function
Screenshot: research/captures/C-SCALAR.png (local only)
`Scalar-valued Function...` (the label has no leading "New"), `Modify`, `Script Function as ▶`,
`View Dependencies`, `Native Compilation Advisor` — `Policies ▶`, `Facets` —
`Start PowerShell` — `Reports ▶` — `Rename`, `Delete` — `Refresh`, `Properties`

### C-SCALAR-SCRIPT — scalar function ▸ Script Function as
Screenshot: research/captures/C-SCALAR-SCRIPT.png (local only)
Enabled with submenu: `CREATE To`, `ALTER To`, `CREATE OR ALTER To`, `DROP To`,
`DROP And CREATE To`, `SELECT To`. Disabled: `INSERT To`, `UPDATE To`, `DELETE To`, `EXECUTE To`.

### C-DBSECURITY — database ▸ Security folder
Screenshot: research/captures/C-DBSECURITY.png, C-DBSECURITY-NEW.png (local only)
`New ▶` — `Reports ▶` — `Refresh`
New ▶: `User...`, `Database Role...`, `Application Role...`, `Schema...`,
`Column Master Key...`, `Column Encryption Key...`, `Database Audit Specification...`,
`Security Policy...`
Children: `Users`, `Roles`, `Schemas`, `Asymmetric Keys`, `Certificates`, `Symmetric Keys`,
`Always Encrypted Keys`, `Database Audit Specifications`, `Security Policies`.

### C-USERS — Users folder
Screenshot: research/captures/C-USERS.png (local only)
`New User...`, `Filter ▶` — `Policies ▶`, `Facets` — `Start PowerShell` — `Reports ▶` — `Refresh`
Children (bare names, sorted): `dbo`, `guest`, `INFORMATION_SCHEMA`, `sys`,
`tsdm_capture_user`. Users that cannot connect (`guest`, `INFORMATION_SCHEMA`, `sys`) carry a
small red badge on the user icon.

### C-USER — database user
Screenshot: research/captures/C-USER.png (local only)
`New User...`, `Script User as ▶` — `Policies ▶`, `Facets` — `Start PowerShell` — `Reports ▶` —
`Rename`, `Delete` — `Refresh`, **`Properties`**

### C-DBROLES — database ▸ Security ▸ Roles folder
Screenshot: research/captures/C-DBROLES.png (local only)
`New ▶` — `Reports ▶` — `Refresh`; New ▶: `New Database Role...`, `New Application Role...`

### C-SRVSECURITY — server ▸ Security folder
Screenshot: research/captures/C-SRVSECURITY.png, C-SRVSECURITY-NEW.png (local only)
`New ▶` — `Reports ▶` — `Refresh`
New ▶: `Login...`, `Server Role...`, `Credential...`, `Audit...`, `Server Audit Specification...`
Children: `Logins`, `Server Roles`, `Credentials`, `Cryptographic Providers`, `Audits`,
`Server Audit Specifications`.

### C-LOGINS — Logins folder
Screenshot: research/captures/C-LOGINS.png (local only)
`New Login...`, `Filter ▶` — `Start PowerShell` — `Reports ▶` — `Refresh`
Logins are listed by name; disabled logins (`sa`, `##MS_Policy…##`) carry a red x badge.

### C-LOGIN — login
Screenshot: research/captures/C-LOGIN.png, C-LOGIN-SCRIPT.png (local only)
`New Login...`, `Script Login as ▶` — `Policies ▶`, `Facets` — `Start PowerShell` —
`Reports ▶` — `Rename`, `Delete` — `Refresh`, **`Properties`**
Script Login as ▶: enabled `CREATE To`, `DROP To`, `DROP And CREATE To`; all other rows disabled.

### C-SRVROLES — Server Roles folder
Screenshot: research/captures/C-SRVROLES.png (local only)
`New Server Role...`, `Filter ▶` — `Start PowerShell` — `Reports ▶` — `Refresh`

### C-SRVROLE — fixed server role (`sysadmin`)
Screenshot: research/captures/C-SRVROLE.png (local only)
`New Server Role...`, `Script Server Role as ▶` — `Policies ▶`, `Facets` — `Start PowerShell` —
`Reports ▶` — `Rename` — `Refresh`, **`Properties`** (no Delete row on a fixed role)

### C-SERVEROBJECTS — Server Objects
Screenshot: research/captures/C-SERVEROBJECTS.png (local only)
`New ▶` — `Reports ▶` — `Refresh` (New ▶ not opened)

### C-REPLICATION — Replication
Screenshot: research/captures/C-REPLICATION.png (local only)
`Configure Distribution...` — `Launch Replication Monitor`, `Generate Scripts...`,
`Update Replication Passwords...` — `New ▶` — `Reports ▶` — `Refresh`

### C-ALWAYSON — Always On High Availability
Screenshot: research/captures/C-ALWAYSON.png (local only)
`New Availability Group Wizard...` (disabled), `New Azure SQL Managed Instance link...` —
`Show Dashboard` — `Reports ▶` — `Refresh`

### C-MANAGEMENT — Management
Screenshot: research/captures/C-MANAGEMENT.png (local only)
`Back Up...`, `Copy Database...`, `Generate Scripts...`, `Import Data...`, `Export Data...` —
`Reports ▶` — `Refresh`

### C-ISCATALOGS — Integration Services Catalogs
Screenshot: research/captures/C-ISCATALOGS.png (local only)
`Create Catalog...`, `Try SSIS in Azure Data Factory`, `Enable Always On Support...` (disabled) —
`Start PowerShell` — `Reports ▶` — `Refresh`

### C-AGENT — SQL Server Agent (service running)
Screenshot: research/captures/C-AGENT.png (local only)
| # | Label (exact) | Submenu | State |
|---|---------------|---------|-------|
| 1 | New | ▶ C-AGENT-NEW | enabled |
| — | separator | | |
| 2 | Multi Server Administration | ▶ | enabled |
| — | separator | | |
| 3 | Start | | disabled |
| 4 | Stop | | enabled |
| 5 | Restart | | enabled |
| — | separator | | |
| 6 | Start PowerShell | | enabled |
| — | separator | | |
| 7 | Reports | ▶ | enabled |
| — | separator | | |
| 8 | Refresh | | enabled |
| 9 | Properties | | enabled |

### C-XEVENT — XEvent Profiler
Screenshot: research/captures/C-XEVENT.png (local only)
`Reports ▶` — `Refresh`

### C-AGENT-NEW, C-AGENT-MSA — SQL Server Agent submenus
Screenshots: research/captures/C-AGENT-NEW.png, C-AGENT-MSA.png (local only)
New ▶: `Job...`, `Schedule...`, `Operator...`, `Alert...`
Multi Server Administration ▶: `Make this a Master...`, `Make this a Target...`

### OE-TREE-SERVER-EXPANDED — children of server-level nodes
Screenshot: research/captures/OE-TREE-SERVER-EXPANDED.png (local only)
- Server Objects: `Backup Devices`, `Endpoints`, `Linked Servers`, `Triggers`
- Management: `Policy Management`, `Data Collection`, `Resource Governor`, `Extended Events`,
  `Maintenance Plans`, `SQL Server Logs`, `Database Mail`, `Distributed Transaction Coordinator`
  (the last two are leaves; the first four have their own icons, the rest are folders)
- SQL Server Agent: `Jobs`, `Job Activity Monitor` (leaf, own icon), `Alerts`, `Operators`,
  `Proxies`, `Error Logs`
- XEvent Profiler: `Standard`, `TSQL` (leaves)
- Jobs: job names (`syspolicy_purge_history`, `TSDM capture job`); a disabled job has a
  different icon badge.

### C-XEVENT-SESSION — XEvent Profiler ▸ Standard
Screenshot: research/captures/C-XEVENT-SESSION.png (local only)
`Stop Session`, **`Launch Session`** — `Reports ▶` — `Refresh`

### C-JOBS — Jobs folder
Screenshot: research/captures/C-JOBS.png (local only)
`New Job...` — `Manage Schedules`, `Manage Job Categories`, `Migrate SSIS Jobs to ADF` —
`View History` — `Filter ▶` — `Start PowerShell` — `Reports ▶` — `Refresh`

### C-JOBACTIVITY — Job Activity Monitor
Screenshot: research/captures/C-JOBACTIVITY.png (local only)
**`View Job Activity`** — `Reports ▶` — `Refresh`

### C-JOB — job (disabled job `TSDM capture job`)
Screenshot: research/captures/C-JOB.png (local only)
| # | Label (exact) | Submenu | State |
|---|---------------|---------|-------|
| 1 | New Job... | | enabled |
| — | separator | | |
| 2 | Start Job at Step... | | enabled |
| 3 | Stop Job | | enabled |
| — | separator | | |
| 4 | Script Job as | ▶ | enabled |
| 5 | View History | | enabled |
| 6 | Enable | | enabled |
| 7 | Disable | | disabled (job is disabled) |
| — | separator | | |
| 8 | Start PowerShell | | enabled |
| — | separator | | |
| 9 | Reports | ▶ | enabled |
| — | separator | | |
| 10 | Rename | | enabled |
| 11 | Delete | | enabled |
| — | separator | | |
| 12 | Refresh | | enabled |
| 13 | **Properties** | | enabled |

## Object Explorer window

### TB-OE — Object Explorer toolbar (left to right)
Tooltips read by hovering; no screenshot file.
| # | Control | Tooltip (exact) | State (server selected) | Notes |
|---|---------|-----------------|-------------------------|-------|
| 1 | `Connect` drop-down button (text + arrow) | | enabled | menu C-OE-CONNECTMENU |
| 2 | plug icon | `Connect Object Explorer` | enabled | |
| 3 | plug with x icon | `Disconnect` | enabled | |
| 4 | square icon | `Stop` | disabled; enabled (red) while a node is loading | |
| 5 | funnel icon | `Filter` | enabled only on a filterable folder | |
| 6 | circular arrow icon | `Refresh (F5)` | enabled | |
| 7 | grouped-items icon | `Group by schema` | enabled | toggle |
| 8 | pulse-line icon | `Show Policy Health State for all nodes` | enabled | toggle |
| 9 | `...` at the far right | | | toolbar overflow |

Title bar of the tool window: caption `Object Explorer`, then a drop-down arrow (window
position menu), a pin (auto hide) and a close button.

### C-OE-CONNECTMENU — Connect drop-down
Screenshot: research/captures/C-OE-CONNECTMENU.png (local only). Each row has an icon.
1. Database Engine...
2. Analysis Services...
3. Integration Services...
4. Reporting Services...
5. Azure Storage...
6. Azure-SSIS Integration Runtime...

### C-OE-TITLEMENU — tool window position menu (drop-down arrow in the title bar)
Screenshot: research/captures/C-OE-TITLEMENU.png (local only). Access keys were underlined here.
| # | Label (exact) | Shortcut | State | Notes |
|---|---------------|----------|-------|-------|
| 1 | Doc&k | | disabled | already docked |
| 2 | Dock in &Tab Group | | enabled | icon |
| 3 | &Auto Hide | | enabled | |
| 4 | Move To &New Window | | enabled | icon |
| — | separator | | | |
| 5 | &Close | Shift+Esc | enabled | icon: x |

## Query editor

### C-EDITOR — query editor text area (empty editor, connected)
Screenshot: research/captures/C-EDITOR.png (local only). Modern menu style with icons and shortcut text.
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Cut | Ctrl+X | | enabled | icon |
| 2 | Copy | Ctrl+C | | enabled | icon |
| 3 | Paste | Ctrl+V | | enabled | icon |
| — | separator | | | | |
| 4 | Document | Ctrl+Alt+D | | enabled | AI-assistant icon |
| 5 | Explain | Ctrl+Alt+E | | enabled | AI-assistant icon |
| 6 | Fix | Ctrl+Alt+F | | enabled | AI-assistant icon |
| 7 | Optimize | Ctrl+Alt+R | | enabled | AI-assistant icon |
| — | separator | | | | |
| 8 | Format SQL | Ctrl+K, Ctrl+Q | | enabled | icon |
| — | separator | | | | |
| 9 | Insert Snippet... | Ctrl+K, Ctrl+X | | enabled | icon |
| 10 | Surround With... | Ctrl+K, Ctrl+S | | enabled | icon |
| — | separator | | | | |
| 11 | Connection | | ▶ (as M-QUERY-CONNECTION-QE) | enabled | |
| 12 | Open Server in Object Explorer | Alt+F8 | | enabled | |
| — | separator | | | | |
| 13 | Execute | Alt+X | | enabled | icon |
| 14 | Display Estimated Execution Plan | Ctrl+L | | enabled | icon |
| 15 | IntelliSense Enabled | Ctrl+B, Ctrl+I | | enabled | icon framed = on |
| 16 | Trace Query in SQL Server Profiler | Ctrl+Alt+P | | enabled | icon |
| 17 | Analyze Query in Database Engine Tuning Advisor | | | disabled | |
| — | separator | | | | |
| 18 | Design Query in Editor... | Ctrl+Shift+Q | | enabled | icon |
| — | separator | | | | |
| 19 | Include Actual Execution Plan | Ctrl+M | | enabled | icon |
| 20 | Include Live Query Statistics | | | enabled | icon |
| 21 | Include Client Statistics | Shift+Alt+S | | enabled | icon |
| — | separator | | | | |
| 22 | Results To | | ▶ (as M-QUERY-RESULTSTO-QE) | enabled | |
| — | separator | | | | |
| 23 | Properties Window | F4 | | enabled | icon |
| — | separator | | | | |
| 24 | Query Options... | | | enabled | icon |

### C-TAB — document tab of a query editor
Screenshot: research/captures/C-TAB.png (local only). One tab open, never saved.
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Save SQLQuery1.sql | Ctrl+S | | enabled | icon |
| 2 | Rename Tab | | | enabled | |
| 3 | Close | Ctrl+W | | enabled | icon: x |
| 4 | Close Other Tabs | | | disabled | |
| 5 | Close Tabs to the Right | | | disabled | |
| 6 | Close All Tabs | | | enabled | icon |
| 7 | Restore Closed Tab | Ctrl+K, Ctrl+Z | | disabled | |
| — | separator | | | | |
| 8 | Move To New Window | | | enabled | icon |
| 9 | Duplicate | | ▶ (not opened) | enabled | |
| — | separator | | | | |
| 10 | Pin Tab | | | enabled | icon |
| — | separator | | | | |
| 11 | Copy Full Path | | | enabled | icon |
| 12 | Open in File Explorer | | | enabled | icon |

### SHELL-QE-OPEN — editor window chrome (new query, nothing executed)
Screenshot: research/captures/SHELL-QE-OPEN.png (local only)
- Tab text: `SQLQuery1.s...MUser (56))`, i.e. `SQLQuery1.sql - <server>.<database> (<login> (<spid>))`
  elided in the middle with `...`; followed by a pin icon and a close (x) icon. Full title in
  the Window menu: `SQLQuery1.sql - DESKTOP-9OIG...DESKTOP-9OIGKR1\VMUser (56))`.
- Right end of the tab row: `...` (tab list) and a gear icon.
- Editor: line-number margin showing `1`; a split handle at the top of the vertical scroll bar.
- Editor bottom margin, left: zoom combo `100 %`; a green check icon with `No issues found`.
  Right: `Ln: 1, Ch: 1`, `TABS`, `CRLF`, `UTF-8` (separate cells).
- Editor status bar (yellow background), left: connection icon and `Connected. (1/1)`.
  Right, cells separated by thin lines: lock icon + `DESKTOP-9OIGKR1 (17.0 RTM)` |
  `DESKTOP-9OIGKR1\VMUser...` (login + spid, truncated) | `TSDM_Capture` | `00:00:00` |
  `Row: 0, Col: 0` | `0 rows`.
- Main window status bar (bottom, dark): `Ready` at the left; `Select Repository` and a bell
  icon at the right.
- SQL Editor toolbar with an editor active, left to right: two connection icon buttons
  (Connect disabled, Change Connection), database combo (`TSDM_Capture`), `Execute` (green
  triangle + text), stop square (disabled), check mark (Parse), estimated-plan icon, query
  options icon, IntelliSense toggle (framed = on), actual-plan icon, live-statistics icon,
  client-statistics icon, results-to-text icon, results-to-grid icon (framed = selected),
  results-to-file icon, comment and uncomment icons, decrease and increase indent icons,
  template-parameters icon, `...` overflow.

## Capture pass of 2026-11-19

Version 22.12, same machine and locale; connected to the local server, database `TSDM_Capture`.
Screenshots were not saved; facts read from the screen.

### C-PROPS-GRID — Properties window grid (query connection selected)
| # | Label (exact) | State |
|---|---------------|-------|
| 1 | Reset | disabled |
| 2 | Commands | enabled, unchecked |
| 3 | Description | enabled, checked |

No Copy item.

### C-OED-HEADER — Object Explorer Details column header
Every folder: `Sort Ascending`, `Sort Descending`, separator, column check list (first `Name`,
checked and disabled), separator, `Reset View`. Checked = shown on the capture profile.

| Folder | Column check list (✓ = shown) |
|--------|-------------------------------|
| Databases | ✓ Name (disabled) · ✓ Name · ✓ Policy Health State · ✓ Availability Group Name · ✓ Containment Type · ✓ Recovery Model · ✓ Compatibility Level · ✓ Collation · ✓ Owner · ✓ Synchronization State · Date Created · ID · Last Backup Date · Last Log Backup Date · Size (MB) · System Database · Data Space Used (KB) · Index Space Used (KB) · Space Available (KB) · Memory Allocated To Memory Optimized Objects (KB) · Memory Used By Memory Optimized Objects (KB) · ANSI NULL Default · Case Sensitive · Default File Group · GUID · Mail Host · Mirroring Status · Ownership Chaining · Primary File Path · Read Only · ANSI NULL Enabled · ANSI Padding Enabled · ANSI Warnings Enabled · Arithabort Enabled · Auto Close Enabled · Auto Create Statistics Enabled · Auto Shrink Enabled · Auto Update Statistics Enabled · Broker Enabled · Full Text Enabled · Mirroring Enabled · Quoted Identifiers · Trustworthy Enabled |
| Tables | ✓ Name · ✓ Schema · ✓ Create Date · ✓ Policy Health State · System Object · Data Space Used (KB) · Index Space Used (KB) · File Group · Replicated · Row Count · Owner · Memory Optimized · Durability · Is Partitioned · Has Compressed Partitions |
| Views | ✓ Name · ✓ Schema · ✓ Create Date · ✓ Policy Health State · ✓ Owner · Date Last Modified · Encrypted |
| Stored Procedures | ✓ Name · ✓ Schema · ✓ Create Date · ✓ Policy Health State · ✓ Owner · Date Last Modified · Marked For Replication · Encrypted · System Object · Recompile · Natively Compiled · Schema Bound · Assembly Name · Class Name |
| Columns (table or view) | ✓ Name · ✓ Policy Health State |
| Indexes | ✓ Name · ✓ Policy Health State · File Group · Fill Factor · Index Type · System Named · Unique · Space Used (KB) · Memory Optimized · Is Partitioned · Has Compressed Partitions · Compression Delay |
| Logins | ✓ Name · ✓ Create Date · ✓ Policy Health State · Default Database · Disabled · Locked · Password Expired · System Object · Login Type · Windows Login Access Type |
| Users | ✓ Name · ✓ Schema · ✓ Create Date · ✓ Policy Health State · Login · Login Type · Date Last Modified · Default Schema |

The Databases list really shows `Name` twice. Column rows display the tree's node text, e.g.
`CustomerId (int, not null)`.

### C-OPTIONS-GEAR — gear button beside a setting (unified Options page)
Appears on hover at the left of the setting's label. Items: `Reset property to default value`
(disabled while the value is the default), `Send feedback`.
