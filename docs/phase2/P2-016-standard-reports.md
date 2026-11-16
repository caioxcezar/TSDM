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

The source states that many nodes offer a set of standard reports that summarize commonly
requested information, but does not enumerate them. The list below is
`UNSPECIFIED (OQ-033)` best guess, limited to reports whose data comes from catalog views and
management views.

| Node | Reports (TSDM set) |
| --- | --- |
| Server | Server Dashboard; Configuration Changes History †; Memory Consumption; Activity - All Blocking Transactions; Activity - All Sessions; Activity - Top Sessions; Performance - Top Queries by Average CPU Time; Performance - Top Queries by Total CPU Time; Performance - Top Queries by Average IO; Performance - Top Queries by Total IO; Schema Changes History † |
| Database | Disk Usage; Disk Usage by Top Tables; Disk Usage by Table; Index Usage Statistics; Index Physical Statistics; All Transactions; All Blocking Transactions; Top Transactions by Age; Backup and Restore Events; Database Consistency History †; Object Execution Statistics; User Statistics |

Reports marked † depend on the default trace and are shown only when it is enabled.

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
2. Reports run on a dedicated connection in the node's context (server or database); loading
   shows a spinner and can be canceled.
3. Missing permission (VIEW SERVER STATE / VIEW DATABASE STATE) → the report shows a message
   block instead of data.
4. Reports never modify data.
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
it. PDF export uses the toolkit's print-to-PDF.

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
- https://learn.microsoft.com/ssms/object/custom-reports-in-management-studio (existence and placement of standard reports)
- https://learn.microsoft.com/ssms/object/use-custom-reports-with-object-explorer-node-properties (node context parameters)
- https://learn.microsoft.com/ssms/tutorials/ssms-tricks (Reports submenu on folders in screenshots)
- https://learn.microsoft.com/sql/relational-databases/performance/performance-dashboard
