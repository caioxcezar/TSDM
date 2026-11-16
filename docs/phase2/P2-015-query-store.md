# P2-015 Query Store reports

## 1. ID & name
`P2-015` Query Store reports

## 2. Purpose
Built-in views over a database's Query Store: find regressed and expensive queries, inspect
their plans over time, and force or unforce a plan.

## 3. Phase / Priority
Phase 2. Priority: could (Top Resource Consuming Queries and Regressed Queries first).

## 4. Layout
Object Explorer: a **Query Store** folder under each database where the feature is enabled
(documented: it appears after enabling and refreshing the database node). Children (the source
names Regressed Queries, Overall Database Consumption, Top Resource Consuming Queries and Query
Wait Statistics; the full set is `UNSPECIFIED (OQ-032)` best guess):

```
📁 Query Store
├─ 📊 Regressed Queries
├─ 📊 Overall Resource Consumption
├─ 📊 Top Resource Consuming Queries
├─ 📊 Queries With Forced Plans
├─ 📊 Queries With High Variation
├─ 📊 Query Wait Statistics
└─ 📊 Tracked Queries
```

Report document tab, title `<report name> [<database>]`. Three panes (documented for Top
Resource Consuming Queries: histogram left, plan summary right, plan below):

```
| Metric: [Duration (ms) ▾]  Statistic: [Total ▾]   [⟳] [▦/📊] [🔍 query text] [Configure] |
+---------------------------------------------+-------------------------------------------+
| Top 25 resource consumers                   | Plan summary for query 42                 |
|  ▇                                          |   •        •   ◦                          |
|  ▇ ▇                                        |      •  •         ◦  ◦   (plan id = color)|
|  ▇ ▇ ▇ ▅ ▃ ▂ ▁                              |  ───────────────────────────── time       |
|  query id                                   | [Force Plan] [Unforce Plan] [Compare]     |
+---------------------------------------------+-------------------------------------------+
| Plan 7 (forced ✔)                                                                       |
|  graphical execution plan (P2-001 viewer)                                               |
+-----------------------------------------------------------------------------------------+
```

## 5. Controls
| Control | Behavior |
| --- | --- |
| Metric | Duration (ms) (default), CPU Time (ms), Logical Reads (KB), Logical Writes (KB), Physical Reads (KB), CLR Time (ms), DOP, Memory Consumption (KB), Row Count, Log Memory Used (KB), Temp DB Memory Used (KB), Wait Time (ms) (the first four are documented). |
| Statistic | Total (default for most), Avg, Max, Min, Std Dev (documented). |
| Refresh | Reloads. |
| Grid/chart toggle | Left pane as bar chart or grid (documented). |
| View query text | Opens the query text in a new editor (documented). |
| Configure | Time interval (Last 5 minutes … Last month, Custom), number of queries returned (Top n), minimum plan count. |
| Bar / row | Selecting a query fills the plan summary. |
| Plan point | Selecting a plan shows it below; Ctrl+click selects a second plan for Compare. |
| Force Plan / Unforce Plan | Confirmation, then forces/unforces the selected plan for the query (documented). A forced plan shows a check mark. |
| Compare | Opens the two selected plans in the comparison view (P2-001; documented). |

Per report differences: **Regressed Queries** adds a comparison of a recent interval against a
history interval; **Query Wait Statistics** shows a bar chart of wait categories and drills into
the queries contributing to the selected category (documented); **Tracked Queries** has a
"Tracking query" id box; **Overall Resource Consumption** shows four time-series charts
(duration, execution count, CPU time, logical reads) with no plan pane.

## 6. Menus & context menus
- Query Store folder: `Refresh`.
- Report node: `Open` (default).
- Database ▸ Properties ▸ **Query Store** page (DLG-004): Operation Mode (Off / Read Only / Read
  Write), Data Flush Interval, Statistics Collection Interval, Max Size (MB), Query Store
  Capture Mode, Size Based Cleanup Mode, Stale Query Threshold (Days), usage pie charts,
  `Purge Query Data` button.

## 7. Behavior
1. The folder is hidden when Query Store is off for the database or the engine does not support
   it.
2. Reports run on their own connection; long queries show a progress overlay and can be
   canceled.
3. Force Plan failure (plan no longer available) shows the server error.
4. Reports are read-only apart from force/unforce.

## 8. Keyboard shortcuts
F5 refresh.

## 9. SQL it runs
Reads: `sys.query_store_query`, `sys.query_store_query_text`, `sys.query_store_plan`,
`sys.query_store_runtime_stats`, `sys.query_store_runtime_stats_interval`,
`sys.query_store_wait_stats`, `sys.database_query_store_options`.
Writes: `EXEC sp_query_store_force_plan @query_id, @plan_id`,
`EXEC sp_query_store_unforce_plan @query_id, @plan_id`, `ALTER DATABASE … SET QUERY_STORE (…)`,
`ALTER DATABASE … SET QUERY_STORE CLEAR`.

## 10. Linux adaptation
None.

## 11. Acceptance criteria
- [ ] A database with Query Store enabled shows a Query Store folder with the report nodes after refresh.
- [ ] Top Resource Consuming Queries shows a bar chart, a plan summary for the selected query and the selected plan's graphical plan.
- [ ] Changing Metric and Statistic reloads the chart.
- [ ] Force Plan marks the plan as forced and `sys.query_store_plan.is_forced_plan` becomes 1; Unforce reverses it.
- [ ] View query text opens the text in a new editor.
- [ ] A database with Query Store off shows no folder.

## 12. Dependencies
P2-001, OE-002, DLG-004, SH-006.

## 13. Sources
- https://learn.microsoft.com/sql/relational-databases/performance/monitoring-performance-by-using-the-query-store
- https://learn.microsoft.com/sql/relational-databases/performance/query-store-usage-scenarios
- https://learn.microsoft.com/sql/relational-databases/performance/tune-performance-with-the-query-store
- https://learn.microsoft.com/sql/relational-databases/performance/manage-the-query-store
- https://learn.microsoft.com/sql/relational-databases/databases/database-properties-query-store-page
