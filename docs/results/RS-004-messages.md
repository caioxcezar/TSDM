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
| (4 rows affected)
|
| Msg 208, Level 16, State 1, Line 3                         ← red
| Invalid object name 'dbo.Custmer'.                         ← red
|
| Completion time: 2026-11-15T14:02:11.1234567-03:00
```

`Commands completed successfully.` and the completion-time line are confirmed by a version 22
screenshot (`research/screenshots/screenshot_20261116_004803.png`: `Completion time:
2025-09-15T13:08:46.3518770-06:00`). Other formats below are `UNSPECIFIED (OQ-035)` best guess.

## 5. Controls

| Element | Behavior |
| --- | --- |
| Text view | Read-only; selectable; Ctrl+C, Ctrl+A; context menu Copy, Select All, Save Results As..., Print.... |
| Error lines | Rendered in red (light theme) / light red (dark theme). Double-click moves the editor caret to the reported line and selects the line. |

## 6. Menus & context menus
`Copy` · `Select All` · `---` · `Save Results As...` (saves the messages text, default
`Messages.txt` †) · `---` · `Print...`.

## 7. Behavior

### Message kinds and formats
| Event | Text |
| --- | --- |
| Statement affected/returned rows (NOCOUNT off) | `(1 row affected)` or `(<n> rows affected)`, followed by a blank line |
| Batch with no row counts and no output | `Commands completed successfully.` |
| PRINT / RAISERROR severity ≤ 10 | the message text as-is, black |
| Error (severity ≥ 11) | two red lines: `Msg <number>, Level <severity>, State <state>, Line <editor line>` then the message text. With a procedure: `Msg <n>, Level <l>, State <s>, Procedure <name>, Line <line>` (line inside the procedure, not translated) |
| Server name in header | when "Suppress provider message headers" is off, lines are prefixed by the provider name † |
| SET STATISTICS IO / TIME output | as sent by the server, black |
| `GO n` loops | `Beginning execution loop` / `Batch execution completed <n> times.` |
| Cancel | `Query was canceled by user.` |
| Timeout | timeout text (QE-003) in red |
| Connection lost | driver error text in red |
| End of run (option "Show completion time", default on) | blank line, `Completion time: <ISO 8601 local time with offset, 7 fractional digits>` |

### Rules
1. Messages appear in arrival order across batches, appended live.
2. **Line translation.** The `Line` in an error header is the line in the editor: server line +
   starting line of the batch − 1 (+ start line of the selection − 1 when a selection ran).
3. Double-click on either line of an error navigates to that line; if the text changed since
   execution, navigation goes to the same line number anyway.
4. Grid mode: the tab always exists after a run. Text mode: messages are inline (RS-003) unless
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
- [ ] `UPDATE` of 3 rows shows `(3 rows affected)`; of 1 row shows `(1 row affected)`.
- [ ] `CREATE TABLE` shows `Commands completed successfully.`
- [ ] `PRINT 'hello'` shows `hello` in black.
- [ ] Selecting from a missing table shows a red `Msg 208, Level 16, State 1, Line <n>` header and the message on the next line.
- [ ] With the failing statement on editor line 7 inside the second batch, the header says `Line 7`.
- [ ] Double-clicking the error moves the caret to that line in the editor.
- [ ] An error raised inside a stored procedure includes `Procedure <name>`.
- [ ] `SET NOCOUNT ON` suppresses the rows-affected lines.
- [ ] The last line is `Completion time: …` in ISO 8601 with the local UTC offset; turning the option off removes it.
- [ ] Canceling a query appends `Query was canceled by user.`
- [ ] Messages from all batches of one run appear in order; the next run starts with an empty tab.

## 12. Dependencies
QE-003, QE-006, QE-008.

## 13. Sources
- https://learn.microsoft.com/ssms/f1-help/database-engine-query-editor-sql-server-management-studio
- https://learn.microsoft.com/ssms/quickstarts/ssms-connect-query-sql-server (Results and Messages tabs screenshot)
- https://learn.microsoft.com/sql/tools/sqlcmd/edit-sqlcmd-scripts-query-editor (rows-affected message example)
- https://learn.microsoft.com/ssms/menu-help/options-query-execution
- Screenshot `research/screenshots/screenshot_20261116_004803.png` (Messages tab).
