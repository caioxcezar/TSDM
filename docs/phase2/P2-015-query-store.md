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

Each report node shows `Open` (bold, double-click); every report opens.

Report document tab, title `<report name> [<database>]`; opening the same report of the same
database again activates its tab. Three panes (documented for Top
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
| Statistic | Total (default for most), Avg, Max, Min, Std Dev (documented). Choosing a metric selects its default statistic: Avg for DOP †, Total for the others. |
| Refresh | Reloads. |
| Grid/chart toggle | Left pane as bar chart or grid (documented). The button names the view it switches to (`Grid` / `Chart`) †; the grid columns are Query Id, Object, Value, Executions, Plans †. |
| View query text | Opens the query text in a new editor (documented). |
| Configure | Time interval (Last 5 minutes … Last month, Custom), number of queries returned (Top n), minimum plan count. † TSDM offers the presets Last 5 minutes, Last 15 minutes, Last 30 minutes, Last hour (default), Last 12 hours, Last day, Last 2 days, Last week and Last month, measured back from the server clock; Custom is not offered yet. Top n defaults to 25 (1–1000), minimum plan count to 1. Apply reloads the report. |
| Bar / row | Selecting a query fills the plan summary. |
| Plan point | Selecting a plan shows it below; Ctrl+click selects a second plan for Compare. A plan list under the chart (`Plan <id>`, `Plan <id> (forced ✔)`, swatch in the plan's color) selects plans from the keyboard †. After a load the previously selected plan stays selected, otherwise the plan of the latest interval is shown †. |
| Force Plan / Unforce Plan | Confirmation, then forces/unforces the selected plan for the query (documented). A forced plan shows a check mark. † The buttons sit under the plan list; Force Plan is enabled for a selected plan that is not forced, Unforce Plan for the forced one, and both are disabled while the report loads. The Yes / No confirmation reads `Do you want to force plan <plan> for query <query>?` (or `unforce`). After the write, the plan summary reloads, so the check mark shows the state Query Store reports (forcing a plan replaces the query's previously forced plan). |
| Compare | Opens the two selected plans in the comparison view (P2-001; documented). |

Per report differences (what each report shows is one table in code, `QueryStore.LayoutFor` †):

- **Regressed Queries** adds a comparison of a recent interval against a history interval († Configure shows
  `Recent:` (default Last hour, every preset but Last month) and `History:` (default Last week, only presets longer
  than Recent; choosing a longer Recent moves History to the shortest longer preset). History covers the time from
  the History preset back to where Recent starts. The heading reads `Top <n> regressed queries: <metric>, <statistic>`,
  the grid columns are Query Id, Object, Regression, Recent, History, Executions (recent), Plans, and the plan summary
  spans the whole History preset).
- **Overall Resource Consumption** shows four time-series charts (duration, execution count, CPU time, logical reads)
  with no plan pane († one bar per runtime-stats interval, totals over every query, the latest interval selected;
  selecting an interval in one chart selects it in all four and a line under the charts lists its four values. Each
  chart is headed `<chart> (total <sum>)`. No Metric, Statistic, Grid/Chart or View query text; Configure offers the
  time interval only).
- **Queries With Forced Plans** † lists every query with a forced plan, whenever it last ran, in a grid (no chart
  toggle) with the columns Query Id, Object, Forced Plan, Plans, Failures (`force_failure_count`), Last Failure
  (`last_force_failure_reason_desc`, blank when none). Heading `Queries with forced plans`; with none,
  `No query has a forced plan.` The plan summary uses Metric / Statistic and the Configure interval (no Top n); the
  forced plan is selected and listed even when it did not run in the interval, so it can always be unforced. After
  Force or Unforce Plan the list reloads.
- **Queries With High Variation** † is laid out as Top Resource Consuming Queries. Statistic offers Std Dev (default)
  and Variation (the standard deviation divided by the average, without unit); changing the metric keeps the
  statistic. For runtime metrics only queries that ran more than once are listed. Heading
  `Top <n> queries with high variation: <metric>, <statistic>`.
- **Query Wait Statistics** shows a bar chart of wait categories and drills into the queries contributing to the
  selected category (documented). † No Metric drop-down (always Wait Time (ms)); Statistic applies to both levels.
  The categories (`wait_category_desc`, server text) are headed `Wait categories: Wait Time (ms), <statistic>`, grid
  columns Wait Category, Value. `View Queries` (beside the heading), Enter or double-click on the selected category
  drills in: the left pane then lists `Top <n> queries waiting on <category>: Wait Time (ms), <statistic>` with the
  usual plan summary and plan, both limited to that category; `Back to Categories` returns with the category still
  selected.
- **Tracked Queries** has a "Tracking query" id box (documented). † Toolbar `Tracking query: [id] [Track]` before
  Metric / Statistic; Track or Enter shows the plan summary of that query, which spans the top pane (no left pane, no
  Grid/Chart toggle); Force / Unforce Plan and View query text act on it; Configure offers the time interval only.
  Before a query is tracked the report reads `Enter a query id in Tracking query and choose Track.`; a query with no
  runtime statistics in the interval reads `Query <id> has no runtime statistics in the selected interval.`

## 6. Menus & context menus
- Query Store folder: `Refresh`.
- Report node: `Open` (default).
- Database ▸ Properties ▸ **Query Store** page (DLG-004): Operation Mode (Off / Read Only / Read
  Write), Data Flush Interval, Statistics Collection Interval, Max Size (MB), Query Store
  Capture Mode, Size Based Cleanup Mode, Stale Query Threshold (Days), usage pie charts,
  `Purge Query Data` button. Rows and behavior: DLG-004 §4 Query Store.

## 7. Behavior
1. The folder is hidden when Query Store is off for the database or the engine does not support
   it. Expanding (or refreshing) a database reads `sys.database_query_store_options.actual_state`;
   a login that cannot read it sees no folder †.
2. Reports run on their own connection; long queries show a progress overlay and can be
   canceled. Each read (top queries, plan summary, plan XML, query text) opens its own connection
   in the database. A failed read shows the server error in the report.
3. Force Plan failure (plan no longer available) shows the server error † in the report, as
   `The plan could not be forced: <error>` (or `unforced`). The plan summary is not reloaded.
4. Reports are read-only apart from force/unforce.

## 8. Keyboard shortcuts
F5 refresh.

## 9. SQL it runs
Reads: `sys.query_store_query`, `sys.query_store_query_text`, `sys.query_store_plan`,
`sys.query_store_runtime_stats`, `sys.query_store_runtime_stats_interval`,
`sys.query_store_wait_stats`, `sys.database_query_store_options`.
Statistics †: runtime stats store per-interval averages, so Total is `SUM(avg_<x> * count_executions)`,
Avg is that total divided by `SUM(count_executions)`, Max / Min use `max_<x>` / `min_<x>`, and
Std Dev pools the interval variances weighted by executions. Wait Time reads
`sys.query_store_wait_stats` (`total_query_wait_time_ms` for Total, unweighted averages of the
other columns). Units: µs → ms, 8 KB pages → KB, log bytes → KB. Top Resource Consuming Queries
keeps intervals whose `end_time` falls in the selected interval, groups by `query_id`, applies
the minimum plan count and orders by the value, descending. Regressed Queries † computes the statistic per query
for the Recent interval (`end_time` in the last Recent minutes) and the History interval (`end_time` from the History
preset back up to the start of Recent), keeps queries that ran in both, and orders by the regression, descending,
listing only regressions above 0. For Total the regression is the additional workload,
`(recent total / recent executions − history total / history executions) × recent executions`, with executions
always counted from `sys.query_store_runtime_stats`. For the other statistics it is `recent − history`.

Queries With Forced Plans † reads `sys.query_store_plan WHERE is_forced_plan = 1` without a time filter. Queries
With High Variation † computes Variation as the pooled standard deviation over the execution-weighted average
(wait time: root mean square of `stdev_query_wait_time_ms` over the mean of `avg_query_wait_time_ms`) and keeps
runtime queries with `SUM(count_executions) > 1`. Query Wait Statistics † groups `sys.query_store_wait_stats` by
`wait_category_desc` over the interval and, once drilled in, adds `wait_category_desc = @wait_category` to the top
queries and the plan summary. Overall Resource Consumption † sums, per runtime-stats interval whose `end_time` falls
in the interval, `avg_duration × count_executions` (ms), `count_executions`, `avg_cpu_time × count_executions` (ms)
and `avg_logical_io_reads × count_executions` (KB).

Writes: `EXEC sp_query_store_force_plan @query_id, @plan_id`,
`EXEC sp_query_store_unforce_plan @query_id, @plan_id`, `ALTER DATABASE … SET QUERY_STORE (…)`,
`ALTER DATABASE … SET QUERY_STORE CLEAR`.

## 10. Linux adaptation
None.

## 11. Acceptance criteria
- [x] A database with Query Store enabled shows a Query Store folder with the report nodes after refresh.
- [x] Top Resource Consuming Queries shows a bar chart, a plan summary for the selected query and the selected plan's graphical plan.
- [x] Changing Metric and Statistic reloads the chart.
- [x] Force Plan marks the plan as forced and `sys.query_store_plan.is_forced_plan` becomes 1; Unforce reverses it.
- [x] View query text opens the text in a new editor.
- [x] A database with Query Store off shows no folder.

## 12. Dependencies
P2-001, OE-002, DLG-004, SH-006.

## 13. Sources
- https://learn.microsoft.com/sql/relational-databases/performance/monitoring-performance-by-using-the-query-store
- https://learn.microsoft.com/sql/relational-databases/performance/query-store-usage-scenarios
- https://learn.microsoft.com/sql/relational-databases/performance/tune-performance-with-the-query-store
- https://learn.microsoft.com/sql/relational-databases/performance/manage-the-query-store
- https://learn.microsoft.com/sql/relational-databases/databases/database-properties-query-store-page
