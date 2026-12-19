# P2-002 Activity Monitor

## 1. ID & name
`P2-002` Activity Monitor

## 2. Purpose
A live dashboard for one server: load graphs, sessions, waits, file I/O and expensive queries,
with the ability to inspect and kill sessions.

## 3. Phase / Priority
Phase 2. Priority: should.

## 4. Layout
Document tab titled `<server> - Activity Monitor`. Six collapsible panes stacked vertically
(documented names and order): **Overview**, **Processes**, **Resource Waits**, **Data File
I/O**, **Recent Expensive Queries**, **Active Expensive Queries**.

```
| ⊟ Overview                                                                       |
|  % Processor Time   Waiting Tasks     Database I/O (MB/sec)   Batch Requests/sec |
|  [▁▂▃▅▂▁ 12 %]     [▁▁▂▁▁ 0]        [▁▃▁▁ 0.4]              [▂▃▅▃ 120]         |
| ⊟ Processes                                                                      |
|  Session ID ▾| User Process ▾| Login ▾| Database ▾| Task State ▾| Command ▾| ... |
|  57          | 1             | sa     | Sales     | RUNNING     | SELECT   | ... |
| ⊞ Resource Waits                                                                 |
| ⊞ Data File I/O                                                                  |
| ⊞ Recent Expensive Queries                                                       |
| ⊞ Active Expensive Queries                                                       |
```
Overview is expanded and the others collapsed on open †. Grid column sets are
`UNSPECIFIED (OQ-030)` best guess:

| Pane | Columns |
| --- | --- |
| Processes | Session ID, User Process, Login, Database, Task State, Command, Application, Wait Time (ms), Wait Type, Wait Resource, Blocked By, Head Blocker, Memory Use (KB), Host Name, Workload Group |
| Resource Waits | Wait Category, Wait Time (ms/sec), Recent Wait Time (ms/sec), Average Waiter Count, Cumulative Wait Time (sec) |
| Data File I/O | Database, File Name, MB/sec Read, MB/sec Written, Response Time (ms) |
| Recent / Active Expensive Queries | Query, Executions/min, CPU (ms/sec), Physical Reads/sec, Logical Writes/sec, Logical Reads/sec, Average Duration (ms), Plan Count, Database (Active adds Session ID, Elapsed Time, Row Count, Allocated Memory) |

## 5. Controls
| Control | Behavior |
| --- | --- |
| Pane header | Click or Ctrl +/- toggles expansion. A collapsed pane stops its queries (documented). |
| Graphs | Four line charts, last 5 minutes †, auto-scaled; refreshed at the refresh interval. |
| Grid column header | Click sorts; drag reorders; drop-down arrow filters by a value from the column (`(All)`, `(Blanks)`, `(NonBlanks)`, distinct values) — sort, reorder and filter are documented. |

## 6. Menus & context menus
- Overview (right-click): `Refresh Interval ▸` 1 s, 5 s, **10 s** (default), 30 s, 1 min, 5 min,
  15 min, 1 hour · `Pause` · `Resume` · `Refresh`.
  TSDM spells the intervals out as `1 second`, `5 seconds`, `10 seconds`, `30 seconds`,
  `1 minute`, `5 minutes`, `15 minutes`, `1 hour` †, shown as radio items with the current
  interval checked. `Pause` is enabled while running and `Resume` while paused; `Refresh` polls
  once even while paused. A failed refresh pauses with a message above the panes. A login without
  VIEW SERVER STATE sees an explanation above the panes, which stay empty with no polling. The
  connection is not opened again until the tab is reopened.
- Processes row: `Details` (last T-SQL batch text dialog with a Kill Process button) ·
  `Kill Process` (confirmation: "Are you sure you want to kill process `<id>`?") · `Show Blocking
  Sessions` † (filters to the blocking chain).
- Expensive query row: `Edit Query Text` (opens in a new editor) · `Show Execution Plan`
  (P2-001).

## 7. Behavior
1. Open with Ctrl+Alt+A, the Standard toolbar button, Tools menu, or server ▸ Activity Monitor.
   Uses its own connection; requires VIEW SERVER STATE (missing → message and empty panes).
2. Each expanded pane polls at the refresh interval; rates are differences between samples.
3. Pause freezes all panes; a banner shows `Paused`. Connection loss pauses automatically and
   logs to the Output window channel `Activity Monitor` (documented channel).
4. Kill requires ALTER ANY CONNECTION; errors are shown in the error box. Killing the monitor's
   own session is refused.
5. Closing the tab closes the connection and stops all polling.
6. The monitor's own queries are excluded from the expensive-query lists †.

## 8. Keyboard shortcuts
Ctrl+Alt+A open · Ctrl+F4 close · F5 refresh · Ctrl+Shift+F filter · F6 cycle panes ·
Ctrl + +/- expand/collapse selected pane · +/- all panes · Ctrl+C copy row · Ctrl+Shift+C copy
cell · Alt+Down open column filter · Ctrl+Alt+Up/Down scroll.

## 9. SQL it runs
| Pane | Sources |
| --- | --- |
| Overview | `sys.dm_os_ring_buffers` / `sys.dm_os_performance_counters` (CPU, batch requests), `sys.dm_os_waiting_tasks` (count), `sys.dm_io_virtual_file_stats` (I/O rate) |
| Processes | `sys.dm_exec_sessions` ⟕ `sys.dm_exec_requests` ⟕ `sys.dm_os_waiting_tasks`; details via `sys.dm_exec_sql_text` |
| Resource Waits | `sys.dm_os_wait_stats` grouped into categories |
| Data File I/O | `sys.dm_io_virtual_file_stats` ⟕ `sys.master_files` |
| Expensive queries | `sys.dm_exec_query_stats` ⨝ `sys.dm_exec_sql_text` (recent); `sys.dm_exec_requests` (active) |
| Kill | `KILL <session id>` |

## 10. Linux adaptation
CPU percentage comes from the engine's own counters, so it works for engines on any host OS; no
OS-level performance counters are read.

## 11. Acceptance criteria
- [ ] Ctrl+Alt+A opens a tab `<server> - Activity Monitor` with the six documented panes in order.
- [ ] Graphs update every 10 seconds by default; the interval can be changed from the Overview context menu.
- [ ] Expanding Processes lists current sessions; collapsing it stops its polling.
- [ ] Columns can be sorted, reordered and filtered from their headers.
- [ ] Kill Process on a test session asks for confirmation and terminates it.
- [ ] Pause stops updates; Resume restarts them.
- [ ] A login without VIEW SERVER STATE gets a clear permission message.

## 12. Dependencies
SH-003, SH-006, OE-004, DLG-001, P2-001 (optional).

## 13. Sources
- https://learn.microsoft.com/sql/relational-databases/performance-monitor/activity-monitor
- https://learn.microsoft.com/sql/relational-databases/performance-monitor/open-activity-monitor-sql-server-management-studio
- https://learn.microsoft.com/ssms/sql-server-management-studio-keyboard-shortcuts (Activity Monitor section)
- https://learn.microsoft.com/ssms/menu-help/options-output-window-page
