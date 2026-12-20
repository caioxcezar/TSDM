# P2-016 Standard reports

## 1. ID & name
`P2-016` Standard reports

## 2. Purpose
Read-only summary reports for a server or database, opened from the Reports submenu of Object
Explorer nodes.

## 3. Phase / Priority
Phase 2. Priority: could.

## 4. Layout
Context menu `Reports ▸ Standard Reports ▸ <report>` on server and database nodes. Each report
opens a document tab titled `<report name> - <timestamp> - <server>` † with a small toolbar and
a scrolling, read-only page of headings, key/value blocks, tables and simple charts:

```
| [⟳ Refresh] [🖨 Print] [⬇ Export ▾]                                    |
|  Disk Usage                                              [Sales]        |
|  on srv01 at 15/11/2026 14:02:11                                        |
|  Total Space Reserved: 576.00 MB   Data Files: 512.00 MB   Log: 64.00 MB|
|  ◔ Data Files Space Usage (pie)      ◔ Transaction Log Space Usage      |
|  ⊞ Disk Space Used by Data Files                                        |
|     Filegroup | Logical Name | Physical Name | Space Reserved | Used    |
```

The report lists were captured from version 22.12 (C-SERVER-REPORTS-STD,
C-DATABASE-REPORTS-STD). Only the server and database nodes have Standard Reports; every other
node's Reports ▸ holds only Custom Reports... (C-TABLES, C-TABLE). TSDM keeps the reports whose
data comes from catalog and management views, in the reference's order; report **content**
(layout, columns, charts) was not captured and stays `UNSPECIFIED (OQ-033)`.

Reference server list (24, no separators): Performance Dashboard, Server Dashboard,
Configuration Changes History, Schema Changes History, Scheduler Health, Memory Consumption,
Activity - All Blocking Transactions, Activity - All Cursors, Activity - Top Cursors, Activity -
All Sessions, Activity - Top Sessions, Activity - Dormant Sessions, Activity - Top Connections,
Top Transactions by Age, Top Transactions by Blocked Transactions Count, Top Transactions by
Locks Count, Performance - Batch Execution Statistics, Performance - Object Execution
Statistics, Performance - Top Queries by Average CPU Time, Performance - Top Queries by Average
IO, Performance - Top Queries by Total CPU Time, Performance - Top Queries by Total IO, Service
Broker Statistics, Transaction Log Shipping Status.

Reference database list (20): Disk Usage, Data Classification, Disk Usage by Top Tables, Disk
Usage by Table, Disk Usage by Partition, Backup and Restore Events, All Transactions, All
Blocking Transactions, Top Transactions by Age, Top Transactions by Blocked Transactions Count,
Top Transactions by Locks Count, Resource Locking Statistics by Objects, Object Execution
Statistics, Database Consistency History, Memory Usage By Memory Optimized Objects, Transaction
Performance Analysis Overview, Index Usage Statistics, Index Physical Statistics, Schema Changes
History, User Statistics.

| Node | Reports (TSDM set) |
| --- | --- |
| Server | Server Dashboard; Configuration Changes History ‡; Schema Changes History ‡; Scheduler Health; Memory Consumption; Activity - All Blocking Transactions; Activity - All Sessions; Activity - Top Sessions; Activity - Top Connections; Top Transactions by Age; Performance - Batch Execution Statistics; Performance - Object Execution Statistics; Performance - Top Queries by Average CPU Time; Performance - Top Queries by Average IO; Performance - Top Queries by Total CPU Time; Performance - Top Queries by Total IO |
| Database | Disk Usage; Disk Usage by Top Tables; Disk Usage by Table; Disk Usage by Partition; Backup and Restore Events; All Transactions; All Blocking Transactions; Top Transactions by Age; Object Execution Statistics; Database Consistency History ‡; Index Usage Statistics; Index Physical Statistics; Schema Changes History ‡; User Statistics |

Reports marked ‡ depend on the default trace and are shown only when it is enabled. Dropped:
Performance Dashboard (separate dashboard tool), cursor reports, Dormant Sessions, the
blocked-count/locks-count transaction reports (`could`), Service Broker, log shipping, data
classification, memory-optimized and transaction-performance reports.

Database report contents †: Disk Usage shows total reserved, data-file and log sizes, a Data
Files and a Transaction Log Space Usage pie (Used / Unused) and the per-file table; Disk Usage by
Top Tables lists the top 1,000 user tables by reserved space with records, reserved, data,
indexes and unused space; Disk Usage by Table lists every table by name with the same columns;
Disk Usage by Partition lists each index partition with records, reserved, used and compression;
Backup and Restore Events shows counts and the last 100 backups and restores; All Transactions
and Top Transactions by Age (oldest 10) list the database's active transactions with session,
age and log use; All Blocking Transactions lists blocked requests with their blocker and wait;
Object Execution Statistics lists the top 100 procedures, triggers and functions by total CPU;
Index Physical Statistics lists fragmentation and page counts (LIMITED scan); User Statistics
groups the database's user sessions by login with a pie; the two ‡ reports list DBCC commands
(event 116) and object create, alter and drop events (46, 47, 164) from the default trace.
Server report contents †: Server Dashboard shows name, version, edition, start time, CPUs,
schedulers, memory and database count, a CPU Time by Database pie and the Configuration Options
table; Configuration Changes History ‡ lists "Configuration option" error-log events (22) and
Schema Changes History ‡ lists object events across databases (tempdb excluded) from the default
trace; Scheduler Health lists the visible schedulers with task and worker counts; Memory
Consumption shows process and system memory, a Top Memory Clerks pie with its table and the buffer
pool by database; Activity - All Blocking Transactions lists blocked requests server-wide; Activity
- All Sessions shows counts, a Sessions by Status pie and every user session; Activity - Top
Sessions shows the top 5 oldest sessions and the top 5 by CPU, memory, reads and writes; Top
Transactions by Age lists the oldest 10 user transactions with type and state; Performance -
Batch Execution Statistics groups cached plans by batch (top 100 by CPU); Performance - Object
Execution Statistics lists the top 100 objects by CPU with their database; the four Top Queries
reports list the top 10 cached statements by average or total CPU and logical IO.
Whether the default trace is enabled is read from `sys.configurations` with the server facts.
A report a login cannot run shows the permission-denied page, including the default-trace
reports (error 8189); views that fall back to the caller's own rows run without it.

## 5. Controls
| Control | Behavior |
| --- | --- |
| Refresh | Re-runs the report's queries. |
| Print | Prints the page. |
| Export ▾ | `HTML...`, `PDF...` †, `CSV (tables only)...`. |
| Table header | Click sorts that table. |
| `⊞` section | Expands/collapses a detail section. |
| Links in cells | Drill into a related report or open the query text in a new editor. |

## 6. Menus & context menus
`Reports ▸ Standard Reports ▸ …`. The reference's `Custom Reports...` entry (user-supplied
report definition files with a run-time warning) is out of scope.

## 7. Behavior
1. Each report is defined declaratively inside TSDM (JSON: parameters from the node context,
   queries, layout blocks), rendered by a built-in viewer. The reference's report-definition
   file format is not used.
   Definitions live in `src/Tsdm.Core/StandardReports/<id>.json` (embedded resources) with
   `id`, `scope` (`server` | `database`), `title`, `permission` (named in the missing-permission
   message), `parameters` (`ServerName`, `DatabaseName`; passed as `@ServerName` /
   `@DatabaseName`), named `queries` and ordered `blocks`: `heading`, `keyValue` (first row),
   `table` (sortable, optionally `collapsible` / `expanded`) and `pieChart` (`labelColumn`,
   `valueColumn`, optional `labelKeys`: label values that are ResX keys and are shown localized †).
   `requiresDefaultTrace: true` marks a ‡ report †. Every text is a ResX key. Field formats: `text`, `integer`, `decimal`,
   `megabytes`, `percent`, `dateTime`. The Standard Reports submenu lists the definitions that
   exist, in the order of the table in §4.
2. Reports run on a dedicated connection in the node's context (server or database); loading
   shows a spinner and can be canceled. Closing the tab cancels a running load.
3. Missing permission (VIEW SERVER STATE / VIEW DATABASE STATE) → the report shows a message
   block instead of data, naming the permission and quoting the server's error (SQL errors
   229, 262, 297, 300, 371 and 916).
4. Reports never modify data: all queries of a run share one transaction that is always rolled
   back.
5. Dates and numbers use the client locale.

## 8. Keyboard shortcuts
F5 refresh · Ctrl+P print · Ctrl+F find in report †.

## 9. SQL it runs
Examples: Disk Usage → `sys.database_files`, `FILEPROPERTY`, `sys.dm_db_log_space_usage`;
Disk Usage by Top Tables → `sys.dm_db_partition_stats` grouped by object; Index Usage →
`sys.dm_db_index_usage_stats`; Top Queries → `sys.dm_exec_query_stats` ⨝
`sys.dm_exec_sql_text`; Blocking → `sys.dm_tran_locks`, `sys.dm_os_waiting_tasks`,
`sys.dm_exec_requests`; Backup and Restore Events → `msdb.dbo.backupset`,
`msdb.dbo.restorehistory`; Server Dashboard → `sys.dm_os_sys_info`, `sys.configurations`,
`sys.dm_exec_sessions`; history reports → `sys.fn_trace_gettable` on the default trace.

## 10. Linux adaptation
The report viewer runtime of the reference is Windows-only; TSDM's built-in renderer replaces
it. PDF export uses the toolkit's print-to-PDF. Print and PDF... †
render the report's text layout (headings, key/value lines, aligned tables, chart values with
percentages) through the query editor's print path; HTML export carries the charts as inline
SVG.

## 11. Acceptance criteria
- [ ] Database ▸ Reports ▸ Standard Reports lists the database reports of the table above.
- [ ] Disk Usage shows total, data and log sizes that match `sys.database_files`, with the two pie charts.
- [ ] Disk Usage by Top Tables lists tables ordered by reserved space with row counts.
- [ ] Refresh updates the timestamp and data.
- [ ] A login without the needed permission sees an explanatory message, not an empty or broken page.
- [ ] Export to HTML writes a self-contained file.
- [ ] No Custom Reports entry exists.

## 12. Dependencies
OE-004, SH-006.

## 13. Sources
- Reference captures (version 22.12): `docs/reference-captures/context-menus.md` C-SERVER-REPORTS, C-SERVER-REPORTS-STD, C-DATABASE-REPORTS, C-DATABASE-REPORTS-STD, C-TABLES and C-TABLE (Reports ▸ Custom Reports only).
- https://learn.microsoft.com/ssms/object/custom-reports-in-management-studio (existence and placement of standard reports)
- https://learn.microsoft.com/ssms/object/use-custom-reports-with-object-explorer-node-properties (node context parameters)
- https://learn.microsoft.com/ssms/tutorials/ssms-tricks (Reports submenu on folders in screenshots)
- https://learn.microsoft.com/sql/relational-databases/performance/performance-dashboard
