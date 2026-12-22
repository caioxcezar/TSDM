# P2-014 XEvent Profiler

## 1. ID & name
`P2-014` XEvent Profiler and live event viewer

## 2. Purpose
A quick live view of statements arriving at a server, built on Extended Events sessions, shown
in a filterable event grid. Also covers starting, stopping and watching existing sessions.

## 3. Phase / Priority
Phase 2. Priority: should for the two profiler sessions and the live grid; could for grouping,
aggregation, export, opening `.xel` files and a session-creation dialog.

## 4. Layout
Object Explorer (documented): a server-level folder **XEvent Profiler** with two children,
**Standard** and **TSQL**. Double-click opens a live viewer tab.

Viewer document tab, title `<server> - XEvent Profiler: Standard (Live Data)` †:

```
| ▶ ⏸ ■ | 🧹 Clear | ▽ Filters... | ▤ Choose Columns... | Σ Grouping... | 🔍 Find | ⬇ Export ▾ | ☑ Auto Scroll |
+----------------------+------------------------+--------------+-----------+----------+---------+----------+
| name                 | timestamp              | batch_text   | client_app| duration | cpu_time| session_id|
+----------------------+------------------------+--------------+-----------+----------+---------+----------+
| sql_batch_completed  | 2026-11-15 14:02:11.12 | SELECT * F...| TSDM      | 1532     | 1000    | 57       |
| rpc_completed        | 2026-11-15 14:02:11.40 | exec sp_...  | app       | 210      | 0       | 61       |
+----------------------+------------------------+--------------+-----------+----------+---------+----------+
| Details                                                                                                  |
| Field            | Value                                                                                 |
| batch_text       | SELECT * FROM dbo.Customers                                                           |
| database_name    | Sales                                                                                 |
```
Upper grid = events (one row each, newest at the bottom); lower **Details** pane = all fields of
the selected event as Field/Value rows. The toolbar and the default column sets are
`UNSPECIFIED (OQ-047)` best guess; the source names these viewer features: choose columns, merge
columns, filters (time range and column value, combined with AND), grouping, aggregation,
export, and context menus on cells and headers.
The Details pane follows the grid's current row; the first row is current when events arrive.
It lists `name`, `timestamp`, then every event field and action in the order the event carries
them. Values wrap and can be selected. A splitter divides the two panes (3:2) †. Auto Scroll is on
when the viewer opens †; with it on, each poll that adds rows scrolls to the newest. Turning it
back on jumps to the newest row. Clear also empties the Details pane.

## 5. Controls
| Control | Behavior |
| --- | --- |
| Start / Pause / Stop | Start resumes the data feed; Pause freezes the grid while the session keeps running; Stop stops the event session. |
| Clear | Empties the grid (session unaffected). |
| Filters... | Dialog: time range (last n minutes/hours or From–To) and a list of `Field | Operator | Value` rows joined by And/Or; operators =, <>, <, >, Contains, Does not contain, Is Null, Is Not Null †. |
| Choose Columns... | Two lists (Available / Selected) with move and order buttons; a "merge columns" section creates a display column from several fields (documented). |
| Grouping... / Aggregation | Group rows by one or more columns; per group show Count or SUM/AVG/MIN/MAX of a numeric column (documented feature; `could`). |
| Export ▾ | `XEL file...` (server-side sessions only †), `CSV file...`, `Table...` (could). |
| Auto Scroll | Keeps the newest row visible. |
| Column header | Click sorts (pauses auto scroll); right-click: Sort Ascending/Descending, Group by this Column, Choose Columns..., Find in Column. |
| Cell context menu | Copy ▸ (Cell, Row, Table), Show Column in Table (from the Details pane), Filter by this Value. |

## 6. Menus & context menus
- XEvent Profiler ▸ Standard / TSQL: `Launch Session` (default action), `Stop Session`.
- Management ▸ Extended Events ▸ Sessions ▸ session: `Start Session` / `Stop Session`,
  `Watch Live Data` (opens this viewer), `Script Session as ▸`, `Delete`, `Properties` (could).
- While a viewer tab is active an **Extended Events** menu appears † with the toolbar commands.

## 7. Behavior
1. Launch: if the session does not exist it is created and started, then the viewer attaches
   (documented: "if a session is not already created, a session is created for you"). Sessions
   are named `QuickSessionStandard` and `QuickSessionTSQL` †.
2. **Standard** captures completed batches and RPCs, logins/logouts, attention and existing
   connections; **TSQL** captures batch/RPC starting events with statement text †.
3. Events stream to the grid; display latency follows the session's maximum dispatch latency
   (documented setting), default 1–3 s.
4. Closing the viewer stops the session on the server by default: option `Stop session when the
   viewer is closed` (on; description: it also interrupts other users watching the same
   session). With the option off, closing asks nothing and leaves the session running; a status line reminds the
   user. Stop Session from the tree stops it. The session is created with no file target (only the
   in-memory ring buffer of §9), so it leaves nothing on disk. Stopping never drops the session.
5. Grid capacity: keeps the most recent 100,000 events in memory †; older rows are dropped and
   a counter shows how many.
6. Customized column layouts can be saved/loaded as a view-settings file (the source mentions
   sharing a `.viewsettings` file); TSDM uses a JSON file (`could`).
7. Requires ALTER ANY EVENT SESSION to create/start and VIEW SERVER STATE to watch; missing
   permission → error box.
8. Out of scope: the session wizard, `.xel` merge, ring-buffer XML display.

## 8. Keyboard shortcuts
Ctrl+F find · Ctrl+R filters (the reference binds Ctrl+R to the Filter dialog in this viewer) ·
Ctrl+C copy · F6 switch grid/details.

## 9. SQL it runs
```sql
IF NOT EXISTS (SELECT 1 FROM sys.server_event_sessions WHERE name = N'QuickSessionStandard')
CREATE EVENT SESSION [QuickSessionStandard] ON SERVER
  ADD EVENT sqlserver.sql_batch_completed (ACTION (sqlserver.client_app_name, sqlserver.database_name,
        sqlserver.server_principal_name, sqlserver.session_id)),
  ADD EVENT sqlserver.rpc_completed (ACTION (…)),
  ADD EVENT sqlserver.login (ACTION (…)), ADD EVENT sqlserver.logout (ACTION (…)),
  ADD EVENT sqlserver.attention (ACTION (…)), ADD EVENT sqlserver.existing_connection (ACTION (…))
  ADD TARGET package0.ring_buffer (SET max_events_limit = 1000)   -- † polling transport
WITH (MAX_DISPATCH_LATENCY = 1 SECONDS, EVENT_RETENTION_MODE = ALLOW_SINGLE_EVENT_LOSS,
      MEMORY_PARTITION_MODE = NONE, TRACK_CAUSALITY = OFF, STARTUP_STATE = OFF);
ALTER EVENT SESSION [QuickSessionStandard] ON SERVER STATE = START;   -- / STOP
```
Live data is read through the engine's event-stream endpoint for the session; where the client
driver stack lacks it, TSDM falls back to a ring-buffer target polled once per second †
(`UNSPECIFIED (OQ-047)`). TSDM's driver stack has no event-stream client, so it always polls:
the profiler sessions are created with the in-memory ring-buffer target above, and Launch
Session adds that target (stopping and restarting the session) when an existing session lacks
it. Each poll reads `sys.dm_xe_session_targets.target_data`, numbers events from the target's
`totalEventsProcessed` to return only new ones, and hides its own polls by a comment marker
found in any event field: the parameterized poll reaches the server as an `sp_executesql` RPC,
so `rpc_*` events carry the marker in `statement`, not `batch_text`.

The server converts the buffer to at most 4 MB of XML. Beyond that it sets `truncated="1"` and
leaves out the newest events: the XML lists events oldest first, and `eventCount` still counts
the omitted ones. TSDM numbers the returned events from `totalEventsProcessed - eventCount + 1`
and continues the next poll after the last event returned, so omitted events appear once older
ones leave the buffer. Until then the status line shows `(n newer events waiting on the
server)` †. Events overwritten between two polls cannot be recovered; the status line counts them
as `(n events missed)` † until Clear. Events that left the buffer before the first poll are not
counted.

## 10. Linux adaptation
The live-stream client library the reference uses is Windows-oriented; the polling fallback
above keeps the feature working on Linux. Event-tracing-for-Windows targets are not shown.

## 11. Acceptance criteria
- [ ] A connected server shows an XEvent Profiler folder with Standard and TSQL.
- [ ] Double-clicking Standard creates/starts the session and opens a live viewer tab.
- [ ] Running a query in an editor makes a `sql_batch_completed` row appear within a few seconds, with its text and duration.
- [ ] Selecting a row shows all its fields in the Details pane.
- [ ] A filter on `database_name = Sales` hides events from other databases.
- [ ] Choose Columns adds or removes grid columns.
- [ ] Pause freezes the grid; Stop Session stops the server session and the node icon turns to the stopped state after refresh.
- [ ] Closing the viewer does not drop the session.

## 12. Dependencies
OE-001, OE-002, OE-003, OE-004, SH-006.

## 13. Sources
- Reference captures (version 22.12): `docs/reference-captures/context-menus.md` C-XEVENT, C-XEVENT-SESSION (sessions `Standard` and `TSQL`, menu Stop Session / **Launch Session** / Refresh); `options.md` XEvent Profiler; `menus.md` M-FILE-OPEN-NC (Merge Extended Event Files...).
- https://learn.microsoft.com/sql/relational-databases/extended-events/use-the-ssms-xe-profiler
- https://learn.microsoft.com/sql/relational-databases/extended-events/advanced-viewing-of-target-data-from-extended-events-in-sql-server
- https://learn.microsoft.com/sql/relational-databases/extended-events/manage-event-sessions-in-the-object-explorer
- https://learn.microsoft.com/ssms/tutorials/scripting-ssms (session start/stop, icons)
- https://learn.microsoft.com/sql/relational-databases/extended-events/targets-for-extended-events-in-sql-server (ring_buffer: 4 MB XML limit and `truncated`)
- https://www.sqlskills.com/blogs/jonathan/why-i-hate-the-ring_buffer-target-in-extended-events/ (oldest events first, newest omitted, `eventCount`)
- https://learn.microsoft.com/ssms/release-notes-22 (Ctrl+R filter in the viewer)
