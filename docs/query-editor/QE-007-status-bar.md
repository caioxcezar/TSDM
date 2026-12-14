# QE-007 Editor status bar

## 1. ID & name
`QE-007` Query editor status bar

## 2. Purpose
The colored strip at the bottom of each query editor showing execution state, server, login,
database, elapsed time and row count, and its per-connection custom color.

## 3. Phase / Priority
Phase 1. Priority: must.

## 4. Layout
Bottom of the query editor document, below the results pane, 22 px high, full document width.
Version 22 screenshots (`screenshot_20261116_004745.png`, `Grid Results and GitHub Copilot.png`,
`results grid focus editor scroll.gif`):

```
+---------------------------------------------------------------------------------------------------+
| ✔ Query executed successfully.    🔒 (local)\SQL2025 (17.0 RTM) | DOMAIN\user (55) | WideWorldImporters | 00:00:00 | Row: 1, Col: 1 | 612 rows |
+---------------------------------------------------------------------------------------------------+
  state icon + text (stretches)       lock + server (version)        login (spid)       database        elapsed     grid position    rows
```

Default background: pale yellow in the light theme (as in the screenshot), muted amber in the
dark theme †. Text color is chosen automatically (black or white) for contrast against the
background.

## 5. Controls

| # | Panel | Type | Content | Default | Behavior |
| --- | --- | --- | --- | --- | --- |
| 1 | State | icon + label, stretches | see state table | `Connected. (1/1)` | Tooltip repeats the text. |
| 2 | Server | lock icon + label | `<server name> (<major.minor> <level>)`, e.g. `srv01 (16.0 RTM)` | — | The lock indicates known connection encryption (shown in every version 22 screenshot of an encrypted connection). See the lock rules below. Tooltip: full version string. Elided at 30 chars with `...` at the end. |
| 3 | Login | label | `<login> (<spid>)` | — | Elided in the middle (screenshot shows `…userconnect...`). |
| 4 | Database | label | current database | — | Updates on database change. |
| 5 | Elapsed | label | `hh:mm:ss` | `00:00:00` | Counts up every second while executing; final value after completion. |
| 5a | Grid position | label | `Row: <n>, Col: <n>` | `Row: 0, Col: 0` | Always shown; 1-based row and column of the current cell of the last focused grid (`Row: 2, Col: 3` after clicking that cell); `Row: 0, Col: 0` before any result (SHELL-QE-OPEN, G-Q1). |
| 6 | Rows | label | `<n> rows` | `0 rows` | Total rows returned by all result sets of the last/current run, formatted with the locale's digit grouping (`1.500 rows` on pt-BR, G-Q3-RESULT). |

Panels are separated by thin vertical lines. Which panels show is configurable (DLG-010 ▸ Text
Editor ▸ Editor Tab and Status Bar, a legacy page in version 22.12 captured on 2026-11-19):
include server name, database name, login name, row count, and selected row and column (all on);
execution time shows `Elapsed` (default) or `End` (wall-clock completion time); status bar
location `Bottom` (default) or `Top`; default colors `Khaki` for single-server connections and
`Pink` for group connections.

The lock uses the session's reported transport encryption status when available. If that status
is unavailable (for example, the login cannot read `sys.dm_exec_connections`), a successful
connection with Mandatory or Strict encryption still shows the lock because those modes require
encryption. With Optional encryption or no known client setting, the status remains unknown and
the lock stays hidden. An Optional connection can be encrypted when the server requires it, so
an absent lock also covers this unknown state.

### State panel values
| State | Icon | Text |
| --- | --- | --- |
| Connected, idle, nothing run yet | plug | `Connected. (1/1)` (SHELL-QE-OPEN; the counter is connected/total connections of the editor) |
| Disconnected | unplugged | `Disconnected.` † |
| Connecting | spinner | `Connecting...` † |
| Executing | spinner | `Executing query...` (G-Q3-EXECUTING) |
| Cancel requested | spinner | `Canceling query...` (G-Q6-CANCELLING) |
| Success | green check | `Query executed successfully.` |
| Errors | yellow warning triangle | `Query completed with errors.` (G-Q4-ERRORS) |
| Canceled | red circle-x | `Query canceled.` (G-Q6-CANCELLED; the Messages tab says `Query was canceled by user.`) |

`Connecting...` and `Disconnected.` remain `UNSPECIFIED (OQ-005)`.

## 6. Menus & context menus
None. Double-click on the Database panel opens the Available Databases list †. Double-click on
Server or Login opens Change Connection †.

## 7. Behavior

### Color coding (documented)
1. A custom color can be attached to a connection in DLG-001 (Connection Properties ▸ Use custom
   color). It can be set for an Object Explorer server (applies to every editor opened from that
   node), for a registered server (P2-004), or for a single editor opened through File ▸ New ▸
   Database Engine Query or Change Connection.
2. The editor status bar uses that color as background for its whole width.
3. Changing the color of an existing Object Explorer server requires disconnecting and
   reconnecting with the new color (documented). Editors already open keep the color they were
   opened with.
4. Colors apply only to database engine query editors.
5. Optional extension † (`could`): tint the tab's bottom border with the same color so the
   server is identifiable from the tab strip.

### Updates
- Elapsed and Rows reset to `00:00:00` / `0 rows` at execution start.
- Rows counts rows as they stream. DML-only runs show `0 rows`.
- Server, Login, Database refresh on connect, change connection and database change.
- While disconnected, panels 2–6 are empty.

### Multi-server queries (P2-004)
When an editor targets a server group the server panel shows the group name and the state panel
`Connected. (n/m)`; out of scope for phase 1.

## 8. Keyboard shortcuts
None.

## 9. SQL it runs
None; values come from the session facts batch (DLG-001 §9) and execution events.

## 10. Linux adaptation
None.

## 11. Acceptance criteria
- [ ] A connected idle editor shows the server with version, `login (spid)`, the database, `00:00:00` and `0 rows`.
- [ ] While a query runs the state reads `Executing query...` and the elapsed time counts up each second.
- [ ] After `SELECT` returning 4 rows the bar reads `Query executed successfully.` and `4 rows`.
- [ ] After a batch with an error the state reads `Query completed with errors.`
- [ ] While cancellation is in progress the state reads `Canceling query...`. After it finishes the state reads `Query canceled.`
- [ ] After `USE msdb` the database panel shows `msdb`.
- [ ] Connecting with a custom red color gives every editor opened from that server a red status bar with readable text.
- [ ] An editor opened via File ▸ New ▸ Database Engine Query with a different color uses that color only for itself.
- [ ] A disconnected editor shows `Disconnected.` and empty server/login/database panels.
- [ ] Two result sets of 3 and 5 rows show `8 rows`.
- [ ] A connection known to be encrypted shows a lock icon before the server name. The lock is hidden when the connection is reported unencrypted or when encryption remains unknown under the rules in §5.
- [ ] A connected editor without grid results shows `Row: 0, Col: 0`, clicking a grid cell in row 3, column 2 shows `Row: 3, Col: 2`, and focusing the editor retains the last focused grid position (configurable via Include selected row and column; SHELL-QE-OPEN, G-Q1).

## 12. Dependencies
QE-001, QE-003, QE-005, DLG-001.

## 13. Sources
- Reference captures (version 22.12): `docs/reference-captures/context-menus.md` SHELL-QE-OPEN; `results-grid.md` G-Q1, G-Q3-EXECUTING, G-Q3-RESULT, G-Q4-ERRORS, G-Q6-CANCELLING, G-Q6-CANCELLED.
- https://learn.microsoft.com/ssms/scripting/status-bar-database-engine-query-editor
- https://learn.microsoft.com/ssms/quickstarts/ssms-connect-query-sql-server (screenshot `query-results.png`)
- https://learn.microsoft.com/ssms/f1-help/connect-to-server-connection-properties-page-database-engine (Use custom color)
- https://learn.microsoft.com/ssms/scripting/color-coding-in-query-editors (status bar section)
- Screenshots in `research/screenshots/`: `screenshot_20261116_004745.png`, `screenshot_20261116_004754.png`, `Grid Results and GitHub Copilot.png`, `results grid focus editor scroll.gif`, `color-theme-options.png`.
