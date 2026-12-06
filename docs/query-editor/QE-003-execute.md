# QE-003 Execute, cancel, parse

## 1. ID & name
`QE-003` Execute query, cancel, parse

## 2. Purpose
Runs the editor's text (or its selection) against the editor's connection, batch by batch;
cancels a running query; checks syntax without running.

## 3. Phase / Priority
Phase 1. Priority: must.

## 4. Layout
No window of its own. Entry points: SQL Editor toolbar (SH-004 controls 4–6), Query menu, editor
context menu, shortcuts. Output appears in the results pane (QE-006) and status bar (QE-007).

## 5. Controls

| Command | Entry points | Enabled when |
| --- | --- | --- |
| Execute | toolbar `▶ Execute`, Query ▸ Execute, context menu, F5, Ctrl+E, Alt+X (the shortcut the version 22 menus display) | editor connected (or connectable) and idle |
| Cancel Executing Query | toolbar `■`, Query menu, Alt+Break (+ Linux alternates) | editor executing |
| Parse | toolbar `✓`, Query ▸ Parse, Ctrl+F5 | editor connected and idle |

## 6. Menus & context menus
SH-002 (Query), QE-001 (context menu).

## 7. Behavior

Discard all incoming results, messages and status updates for an execution as soon as it is canceled or superseded, or its tab closes. This includes callbacks already queued for display.

### What text is executed (documented)
- If there is a selection: exactly the selected text.
- If there is no selection: the entire editor contents.
- A column (box) selection executes the selected fragments joined by line breaks †.
- Collapsed outlining regions are included in full.

### Batch splitting
1. The text is split into batches on lines consisting only of the batch separator word (default
   `GO`, case-insensitive, option in QE-008), optionally surrounded by white space and followed
   by a `--` comment.
2. `GO <n>` (n a positive integer) executes the preceding batch n times. Before the first of n
   runs the Messages tab gets `Beginning execution loop`; after the last,
   `Batch execution completed <n> times.` †
3. The separator is recognized only outside string literals and block comments (also outside
   quoted and bracketed identifiers; block comments nest). A line with anything else after the
   word, such as `GO 0`, `GO 3x` or `GO /* note */`, is not a separator line and stays in the
   batch as SQL, so the server reports it †.
4. Empty batches are skipped.
5. The separator is never sent to the server.
6. Line numbers reported in errors are translated to editor line numbers: server line + the
   batch's starting line offset (+ the selection's starting line when a selection was run).

### Execute flow
1. If the editor is disconnected, show DLG-001 first; cancel → nothing happens.
2. If the result destination is File, ask for the file name now (RS-003).
3. Enter executing state: toolbar per SH-004 §7.2; tab title suffix; status bar `Executing
   query...` with running elapsed timer (QE-007); results pane is shown and **cleared**
   (previous grids, text and messages are discarded).
4. For each batch in order: send it; stream result sets to the Results tab and
   informational/error messages to the Messages tab as they arrive (QE-006, RS-004).
5. Batch failure does **not** stop later batches (each batch is independent), except: a
   connection-terminating error (severity ≥ 20) stops everything and marks the editor
   disconnected; in SQLCMD mode `:on error exit` stops (P2-008).
6. After the last batch: leave executing state; set final status (below); focus stays where it
   was; the active results tab is chosen per QE-006 §7.
7. `USE <db>` or any database change in a batch updates the database selector, tab title and
   status bar immediately after that batch.

### Final status (also shown in QE-007)
| Outcome | Status text | Status icon |
| --- | --- | --- |
| All batches succeeded | `Query executed successfully.` | green check |
| At least one error message (severity ≥ 11) | `Query completed with errors.` | yellow warning triangle |
| Canceled by user | `Query canceled.` | red circle-x |
| Connection lost | `Disconnected.` | gray |

The first three were captured in version 22.12 (G-Q1, G-Q4-ERRORS, G-Q6-CANCELLED);
`Disconnected.` remains `UNSPECIFIED (OQ-005)`.

### Cancel (documented)
1. Sends an attention/cancel request for the running batch. Remaining batches are not run.
2. The status shows `Canceling query...` until the server acknowledges (G-Q6-CANCELLING).
   Some queries cannot stop immediately, and rollbacks can delay completion. The UI stays
   responsive, and Cancel becomes disabled after the first press.
3. Rows already displayed stay. Messages tab ends with `Query was canceled by user.` and has no
   completion-time line. In G-Q6-CANCELLED (`SELECT 1; WAITFOR DELAY …; SELECT 2;` cancelled
   during the wait) the first result set had not reached the client and no Results tab was shown;
   G-Q6-CANCELLED-AFTER-RESULT confirms that rows already visible from an earlier batch stay available.
4. Any transaction opened by the script stays open on the session unless the server rolled it
   back; TSDM does not issue ROLLBACK on cancel.

### Parse (documented)
1. Parses the selection or the whole text without executing: each batch is sent with
   `SET PARSEONLY ON` in effect. A `GO n` batch is checked once.
2. Results pane shows only the Messages tab with `Commands completed successfully.` or the
   syntax errors (RS-004 format). Double-clicking an error moves the caret to the line.
3. Parse checks syntax only; missing objects are not reported.
   At the start of a batch, TSDM flags unqualified `SELEC` as a misspelling of `SELECT`.
   SQL Server otherwise accepts it as an implicit procedure call. Use `EXEC SELEC` for a
   procedure with that name.
4. Status text after parse: `Query executed successfully.` or `Query completed with errors.`

### Timeouts and limits
- Execution time-out from QE-008 (default 0 = none). On timeout the batch is canceled and
  Messages shows `Execution Timeout Expired. The timeout period elapsed prior to completion of
  the operation or the server is not responding.` †
- `SET ROWCOUNT` and `SET TEXTSIZE` from QE-008 are applied at connect and when options change.

### Concurrency
- One execution at a time per editor. Different editors execute concurrently on their own
  connections.
- Executing does not block the UI; the user can switch tabs, edit text, browse Object Explorer.

### Connection loss during execution
Error in Messages (`A transport-level error has occurred…` from the driver), status
`Disconnected.`; next Execute attempts to reconnect silently with the stored parameters and, on
success, runs † (session state such as temp tables is gone; a message line
`Connection was re-established.` † notes this).

- This applies whenever a run leaves the session unusable: a transport failure, a
  connection-terminating error, or a session that fails the reuse check after cancel or time-out.
- The reconnect restores the database the lost session last reported and reapplies the editor's
  Query Options (QE-008) before the run. The status bar shows the new session's SPID. The
  `Connection was re-established.` line is the first line of the cleared Messages output.
- If reconnecting or restoring the database fails, Execute falls back to Execute flow 1: DLG-001
  opens pre-filled with the last parameters †. The query never runs silently in another database.
  Database names compare case-sensitively, so a case-sensitive instance never skips the restore.
- If the new connection drops while its Query Options are restored, the reconnect has failed
  too: the new session is closed and DLG-001 opens pre-filled †. An option the server rejects on
  a connection that is still open does not fail the reconnect; the run retries it and reports
  the error in Messages.
- A run that finds its session's connection closed treats the session as lost, so the next
  Execute reconnects instead of reusing it. This includes a run that sends nothing, such as a
  script of only batch separators, after a failed Available Databases refresh closed the
  connection; the reconnect still restores the last observed database.
- With Results to File, the Save Results chooser (Execute flow 2) opens before the silent
  reconnect. Canceling it runs nothing and leaves the editor disconnected, with the status bar
  and previous results unchanged (RS-003 §7); the next Execute tries again. The chosen file is
  opened only after the editor is connected, so a failed reconnect followed by a canceled
  DLG-001 leaves it untouched.
- The last database is the one the session reported while its connection was open. A closed
  connection reports its initial catalog instead, so TSDM ignores it.
  A batch that starts on a connection that is already closed (for example, after a failed
  Available Databases refresh) sends nothing, so the reconnect keeps the last observed database.
- If the lost batch changed the database (`USE`) but the connection closed before TSDM could read
  the new database, the database context is unknown. Execute does not reconnect silently; it
  falls back to DLG-001 pre-filled †, so the query never runs in the old database.
- The context is also unknown when the transport breaks before a `USE` response reaches TSDM:
  a lost batch that confirmed fewer database changes than it has `USE` statements falls back to
  DLG-001 the same way. A `USE` in a branch that did not run counts too, which only makes the
  fallback more cautious. Only the `USE HINT` and `USE PLAN` query hints inside `OPTION (...)`
  are not counted. A top-level `USE hint` or `USE plan` changes to a database with that name.
- A count of confirmed changes only shows that the last change was confirmed when each `USE` runs
  at most once. A loop (`WHILE`, `GOTO`) can repeat a `USE`, and dynamic SQL or a procedure call
  (`EXEC`, `EXECUTE`, or a procedure named as the batch's first statement) can run a `USE` that
  the text does not show. A lost batch with such a construct that has `USE` statements or
  confirmed any database change falls back to DLG-001, whatever the counts. Otherwise it also falls back
  when it confirmed more changes than it has `USE` statements.
- Cancel discards the run's late output, but not its database state. A canceled run whose
  session fails the reuse check restores the database the session confirmed, or falls back to
  DLG-001 when that database is unknown. In a multi-batch script, this is the database confirmed
  by the latest batch that reported one, so a `USE` confirmed by an earlier batch survives a later
  batch that starts on a closed connection and reports no database. This also holds when Cancel
  stops a later batch before it runs, for example while it waits for the session's command lock.
- If restoring Query Options hides a drop (for example, with "Suppress error messages from
  unsupported settings" on), the closed connection still fails the reconnect.
- The silent attempt never prompts. Entra MFA uses only cached sign-in; when sign-in needs a
  browser or device code, Execute falls back to DLG-001 instead.
- Parse stays disabled until the editor is connected again.
- Disconnect All and Disconnect after the query executes (QE-008) forget the lost connection,
  so the next Execute shows DLG-001. Connecting through DLG-001 replaces it.

### Transactions
TSDM never wraps user batches in a transaction. Implicit transactions follow the QE-008 option.
The open-transaction check happens on close (QE-001).

Before reusing a session after cancellation or timeout, the driver checks that the same
session can still execute a command. If the check fails or the connection terminates, the
driver closes it and reports that the caller needs a new session.

## 8. Keyboard shortcuts
F5, Ctrl+E or Alt+X Execute · Alt+Break (Alt+Pause; Ctrl+Shift+Esc †) Cancel · Ctrl+F5 Parse ·
Alt+F1, Ctrl+0…9 query shortcuts (SH-007 §7.4).

## 9. SQL it runs
- User batches, verbatim.
- Parse: `SET PARSEONLY ON;` → each batch → `SET PARSEONLY OFF;` on the same session.
  The check neutralizes any SET option in the input that would turn PARSEONLY off. It restores
  the editor's QUOTED_IDENTIFIER setting after checking scripts that change it at parse time.
- After each batch †: nothing extra is sent; database changes are detected from the protocol's
  environment-change notification, and `@@SPID`/login stay constant for the session.
- Options batch at connect (QE-008).

## 10. Linux adaptation
Cancel shortcut alternates (SH-007 §10).

## 11. Acceptance criteria
- [ ] Queue a row, a message and a completion status. Cancel, start another execution, or close the tab before delivery. In each case the late events are discarded. After Cancel, previously displayed rows and the local canceled status remain visible until the next execution.
- [ ] Pressing F5 with no selection runs the whole editor contents.
- [ ] Pressing F5 with a selection runs only the selected text.
- [ ] `SELECT 1` / `GO` / `SELECT 2` produces two result sets from two batches; `GO` is never sent to the server.
- [ ] `PRINT 'x'` / `GO 3` prints `x` three times.
- [ ] `go` in lower case and `GO -- comment` are both recognized; `GO` inside a string literal is not.
- [ ] A syntax error in batch 2 of 3 reports the editor line number of the error and batches 1 and 3 still run.
- [ ] During execution the Cancel button is enabled and Execute is disabled; pressing Cancel ends a `WAITFOR DELAY '00:01:00'` within a few seconds and shows the canceled status.
- [ ] Ctrl+F5 on `SELEC 1` reports a syntax error without executing; on `SELECT * FROM missing_table` it reports success.
- [ ] Each Execute clears the previous results and messages.
- [ ] Two editors can execute at the same time.
- [ ] Executing in a disconnected editor opens the Connect dialog first.
- [ ] After `USE tempdb` executes, the database selector shows tempdb.
- [ ] With execution time-out 5, `WAITFOR DELAY '00:00:10'` is stopped after about 5 seconds with a timeout message.

## 12. Dependencies
QE-001, QE-005, QE-006, QE-007, QE-008, RS-004, SH-004.

## 13. Sources
- Reference captures (version 22.12): `docs/reference-captures/menus.md` M-QUERY-QE; `results-grid.md` G-Q1, G-Q3-EXECUTING, G-Q4-ERRORS, G-Q5-SYNTAX, G-Q6-CANCELLING, G-Q6-CANCELLED.
- https://learn.microsoft.com/ssms/f1-help/database-engine-query-editor-sql-server-management-studio (Execute, Cancel, Parse descriptions)
- https://learn.microsoft.com/ssms/menu-help/options-query-execution (batch separator, time-out, ROWCOUNT, TEXTSIZE)
- https://learn.microsoft.com/ssms/sql-server-management-studio-keyboard-shortcuts
- https://learn.microsoft.com/ssms/quickstarts/ssms-connect-query-sql-server (status text screenshot)
- https://learn.microsoft.com/ssms/scripting/database-engine-scripting
