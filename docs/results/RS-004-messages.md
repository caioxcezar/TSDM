# RS-004 Messages tab

## 1. ID & name
`RS-004` Messages tab

## 2. Purpose
Shows everything the server and client report about an execution that is not a result set:
row counts, PRINT/RAISERROR output, errors with line numbers, statistics output and the
completion time.

## 3. Phase / Priority
Phase 1. Priority: must.

## 4. Layout
Second tab of the results pane (grid mode). Read-only text view, "Text Results" font, no wrap.

```
| ▦ Results | 🗎 Messages |
| Changed language setting to us_english.
| hello from print
| Msg 8134, Level 16, State 1, Line 3                        ← red
| Divide by zero error encountered.                          ← red
| Msg 208, Level 16, State 1, Line 4                         ← red
| Invalid object name 'dbo.NoSuchTable'.                     ← red
|
| (1 row affected)
|
| Completion time: 2026-11-16T14:26:31.3043396-03:00
```

The example is the exact output of G-Q4-ERRORS (shortened). The view uses a monospaced
(Courier-like) font, black on white, with a text caret; it has its own bottom margin with zoom,
issue indicator, `Ln/Ch`, `TABS`, line-ending and encoding cells.

`Commands completed successfully.` and the completion-time line are confirmed by a version 22
screenshot (`research/screenshots/screenshot_20261116_004803.png`: `Completion time:
2025-09-15T13:08:46.3518770-06:00`). Row counts, error headers, informational lines, cancellation and the completion line were
captured from version 22.12 (G-Q1-MESSAGES … G-Q6-CANCELLED). Rows still marked † were not
observed (`UNSPECIFIED (OQ-035)`).

## 5. Controls

| Element | Behavior |
| --- | --- |
| Text view | Read-only; selectable; Ctrl+C, Ctrl+A; context menu Copy, Select All, Save Results As..., Print.... |
| Error lines | Rendered in red (light theme) / light red (dark theme). Double-click moves the editor caret to the reported line and selects it when it refers to the current editor. Procedure-relative lines are displayed without a link. |

## 6. Menus & context menus
The reference (G-MSG-CTX) shows the text editor's menu: `Cut` (Ctrl+X) · `Copy` (Ctrl+C) ·
`Paste` (Ctrl+V) · `Show Clipboard History` · `Duplicate` · `Delete` · `---` · `Save Results As...`
· `---` · `Page Setup...` · `Print...`, even though the pane is read-only. TSDM shows `Copy` ·
`Select All` · `---` · `Save Results As...` (default name `Messages.txt` †) · `---` ·
`Page Setup...` · `Print...`.

## 7. Behavior

### Message kinds and formats
| Event | Text |
| --- | --- |
| Statement affected/returned rows (NOCOUNT off) | `(1 row affected)`, `(0 rows affected)` or `(<n> rows affected)` with no digit grouping (`(1500 rows affected)`); preceded and followed by a blank line, including at the start and end of Messages (G-UPDATE-COUNT-WITHOUT-COMPLETION) |
| Batch with no row counts and no output | `Commands completed successfully.` |
| PRINT / RAISERROR severity ≤ 10 / informational (`Changed language setting to us_english.`) | the message text as-is, black, no blank line before or after |
| Error (severity ≥ 11) | two red lines, no blank line between consecutive errors; `RAISERROR` with a message text reports `Msg 50000`: `Msg <number>, Level <severity>, State <state>, Line <editor line>` then the message text. With a procedure: `Msg <n>, Level <l>, State <s>, Procedure <name>, Line <line>` (line inside the procedure, not translated) |
| Server name in header | when "Suppress provider message headers" is off, server messages have a `Microsoft.Data.SqlClient: ` prefix † |
| SET STATISTICS IO / TIME output | as sent by the server, black |
| `GO n` loops | `Beginning execution loop` / `Batch execution completed <n> times.` |
| Cancel | `Query was canceled by user.` in black, and **no** completion-time line; previously displayed results stay available. Messages is the only tab when no result set was displayed (G-Q6-CANCELLED and G-Q6-CANCELLED-AFTER-RESULT) |
| Timeout | timeout text (QE-003) in red |
| Connection lost | driver error text in red |
| End of run (option "Show completion time", default on) | blank line, `Completion time: yyyy-MM-ddTHH:mm:ss.fffffff±hh:mm` (local time). In text mode two blank lines precede it (RS-003) |

### Rules
1. Messages appear in arrival order across batches, appended live.
2. **Line translation.** The `Line` in an error header is the line in the editor: server line +
   starting line of the batch − 1 (+ start line of the selection − 1 when a selection ran).
3. Double-click on either line of an editor-linked error navigates to that line; if the text changed since
   execution, navigation goes to the same line number anyway.
4. Grid mode: the Messages tab always exists after a run; the Results tab exists only when at
   least one result set was returned (G-Q5-SYNTAX shows only `Messages`). When a run reports
   errors, the Messages tab is selected automatically; otherwise Results is selected. Text mode: messages are inline (RS-003) unless
   separated by option.
5. The tab title stays `Messages`; when a run produced errors and the Results tab is active, the
   Messages tab shows a small red dot † until viewed.
6. Parse (QE-003) writes only here.
7. Cleared at the start of each execution.
8. Very long single messages are not truncated.
9. Informational messages from the server during connect (database context change) are not
   shown †.

## 8. Keyboard shortcuts
Ctrl+C, Ctrl+A, F6 (back to editor), Enter on an error line = navigate †.

## 9. SQL it runs
None.

## 10. Linux adaptation
None.

## 11. Acceptance criteria
- [ ] `UPDATE` of 3 rows shows `(3 rows affected)`; of 1 row shows `(1 row affected)`. An UPDATE-only run with completion time disabled shows a blank line on each side of the count.
- [ ] `CREATE TABLE` shows `Commands completed successfully.`
- [ ] `PRINT 'hello'` shows `hello` in black.
- [ ] Selecting from a missing table shows a red `Msg 208, Level 16, State 1, Line <n>` header and the message on the next line.
- [ ] With the failing statement on editor line 7 inside the second batch, the header says `Line 7`.
- [ ] Double-clicking the error moves the caret to that line in the editor.
- [ ] A batch with an error and a result set selects the Messages tab automatically and the editor status bar shows `Query completed with errors.`.
- [ ] Cancelling a running batch shows `Query was canceled by user.` with no completion-time line.
- [ ] An error raised inside a stored procedure includes `Procedure <name>`.
- [ ] `SET NOCOUNT ON` suppresses the rows-affected lines.
- [ ] The last line is `Completion time: …` in ISO 8601 with the local UTC offset; turning the option off removes it.
- [ ] Canceling a query preserves displayed results and appends `Query was canceled by user.` after messages already shown.
- [ ] Messages from all batches of one run appear in order; the next run starts with an empty tab.

## 12. Dependencies
QE-003, QE-006, QE-008.

## 13. Sources
- Reference captures (version 22.12): `docs/reference-captures/results-grid.md` G-Q1-MESSAGES, G-Q2-MESSAGES, G-Q3-MESSAGES, G-Q4-ERRORS, G-Q5-SYNTAX, G-Q6-CANCELLED, G-MSG-CTX.
- https://learn.microsoft.com/ssms/f1-help/database-engine-query-editor-sql-server-management-studio
- https://learn.microsoft.com/ssms/quickstarts/ssms-connect-query-sql-server (Results and Messages tabs screenshot)
- https://learn.microsoft.com/sql/tools/sqlcmd/edit-sqlcmd-scripts-query-editor (rows-affected message example)
- https://learn.microsoft.com/ssms/menu-help/options-query-execution
- Screenshot `research/screenshots/screenshot_20261116_004803.png` (Messages tab).
