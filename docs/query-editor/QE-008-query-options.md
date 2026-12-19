# QE-008 Query Options

## 1. ID & name
`QE-008` Query Options dialog

## 2. Purpose
Per-editor execution and result settings (row limit, text size, time-out, batch separator, SET
options, grid and text formatting). The same pages appear in Tools ▸ Options as the defaults for
new editors.

## 3. Phase / Priority
Phase 1. Priority: must for Execution ▸ General and the ANSI SET options; should for Results
pages.

## 4. Layout
Modal, resizable dialog titled `Query Options` (close button only, size grip at the bottom
right). Default size ≈ 637×402; at that size the right part of wide pages is cut and the page
area shows a horizontal scroll bar, so TSDM opens it at 760×460. Tree on the left (≈ 157 px,
with tree lines and +/- boxes), page on the right, `Reset to Default` above a rule at the
bottom right of the page area, then `OK` (default), `Cancel`, `Help` (D-QUERYOPTIONS).

```
+-- Query Options ------------------------------------------------------ [X] +
| ⊟ Execution        | Specify the maximum number of rows to return before  |
|     General        | the server stops processing your query.               |
|     Advanced       |   SET ROWCOUNT:           [0              ⇅]          |
|     ANSI           | Specify the maximum size of text and ntext data       |
| ⊟ Results          | returned from a SELECT statement.                     |
|     Grid           |   SET TEXTSIZE:           [2147483647     ⇅] bytes    |
|     Text           | An execution time-out of 0 indicates an unlimited     |
|     Multiserver    | wait (no time-out).                                   |
|                    |   Execution time-out:     [0              ⇅] seconds  |
|                    | Specify a word or character that can be used to       |
|                    | separate batches.                                     |
|                    |   Batch separator:        [GO               ]         |
|                    | [x] Check for open transactions before closing T-SQL  |
|                    |     query windows                                     |
|                    |                              [ Reset to Default ]     |
+--------------------+-------------------------------------------------------+
|                                            [ OK ]  [ Cancel ]  [ Help ]    |
+----------------------------------------------------------------------------+
```

The dialog opens on Execution ▸ General. Every page was captured from version 22.12; the same
settings appear (with longer, sentence-style labels and descriptions) in Tools ▸ Options ▸
Query Execution / Query Results (DLG-010).

## 5. Controls

### Execution ▸ General
| Control | Type | Label (exact) | Default | Behavior |
| --- | --- | --- | --- | --- |
| caption | label | `Specify the maximum number of rows to return before the server stops processing your query.` | | |
| SET ROWCOUNT | spin box | `SET ROWCOUNT:` | 0 | 0 = all rows. >0 stops each statement after that many rows. |
| caption | label | `Specify the maximum size of text and ntext data returned from a SELECT statement.` | | |
| SET TEXTSIZE | spin box | `SET TEXTSIZE:` … `bytes` | 2147483647 | Max bytes returned for large text types. Does not affect xml. |
| caption | label | `An execution time-out of 0 indicates an unlimited wait (no time-out).` | | |
| Execution time-out | spin box | `Execution time-out:` … `seconds` | 0 | 0 = wait forever. |
| caption | label | `Specify a word or character that can be used to separate batches.` | | |
| Batch separator | text box | `Batch separator:` | `GO` | Word that splits batches (QE-003). Must be non-empty, no spaces. |
| Open transactions check | check box | `Check for open transactions before closing T-SQL query windows` | on | QE-001. Present in both this dialog and Tools ▸ Options. |
| Reset to Default | button | `Reset to Default` | — | Resets this page. |

Only in Tools ▸ Options (DLG-010): `Open new queries in SQLCMD mode by default` (off, P2-008),
`Include actual execution plan by default`, `Include client statistics by default`,
`Include live query statistics by default` (all off), `Prompt to save unsaved T-SQL query windows
on close` (on, QE-001).

### Execution ▸ Advanced
Caption `Specify the advanced execution settings.` The nine SET check boxes are laid out in two
columns (left: NOCOUNT, NOEXEC, PARSEONLY, CONCAT_NULL_YIELDS_NULL, XACT_ABORT ON; right:
ARITHABORT, SHOWPLAN_TEXT, STATISTICS TIME, STATISTICS IO); the rest follow one per row.

| Control | Type | Label (exact) | Default |
| --- | --- | --- | --- |
| SET NOCOUNT | check | `SET NOCOUNT` | off |
| SET NOEXEC | check | `SET NOEXEC` | off |
| SET PARSEONLY | check | `SET PARSEONLY` | off |
| SET CONCAT_NULL_YIELDS_NULL | check | `SET CONCAT_NULL_YIELDS_NULL` | on |
| SET XACT_ABORT | check | `SET XACT_ABORT ON` | off |
| SET ARITHABORT | check | `SET ARITHABORT` | on |
| SET SHOWPLAN_TEXT | check | `SET SHOWPLAN_TEXT` | off |
| SET STATISTICS TIME | check | `SET STATISTICS TIME` | off |
| SET STATISTICS IO | check | `SET STATISTICS IO` | off |
| Isolation level | drop-down: READ UNCOMMITTED, READ COMMITTED, REPEATABLE READ, SERIALIZABLE, SNAPSHOT (list not opened †) | `SET TRANSACTION ISOLATION LEVEL:` | READ COMMITTED |
| Deadlock priority | drop-down: LOW, NORMAL (list not opened †) | `SET DEADLOCK_PRIORITY:` | NORMAL |
| Lock time-out | spin + `milliseconds` | `SET LOCK TIMEOUT:` | -1 |
| Query governor | spin | `SET QUERY_GOVERNOR_COST_LIMIT:` | 0 |
| Provider headers | check | `Suppress provider message headers` | on |
| Disconnect | check | `Disconnect after the query executes` | off |
| Completion time | check | `Show completion time` | on |
| Unsupported settings | check | `Suppress error messages from unsupported settings` | off |
| Always Encrypted parameterization | check | `Enable Parameterization for Always Encrypted` | off; disabled in TSDM (out of scope) |

### Execution ▸ ANSI
Caption `These settings collectively specify some of the SQL-92 standard query execution
behavior.` `SET ANSI_DEFAULTS` on its own row, then the seven settings indented in two columns.

| Control | Default |
| --- | --- |
| SET ANSI_DEFAULTS (master check; sets the rest; indeterminate when mixed) | off |
| SET QUOTED_IDENTIFIER | on |
| SET ANSI_NULL_DFLT_ON | on |
| SET IMPLICIT_TRANSACTIONS | off |
| SET CURSOR_CLOSE_ON_COMMIT | off |
| SET ANSI_PADDING (right column) | on |
| SET ANSI_WARNINGS (right column) | on |
| SET ANSI_NULLS (right column) | on |

### Results ▸ Grid
Caption `Specify the options for displaying the result set in grid format.`
| Control | Type | Label (exact) | Default |
| --- | --- | --- | --- |
| Include query | check | `Include the query in the result set` | off |
| Headers when dragging | check | `Include column headers when dragging result sets` | off |
| Retain CR/LF | check | `Retain CR/LF on copy or save` | **off** |
| Discard results | check | `Discard results after execution` | off |
| Separate tab | check | `Display results in a separate tab` | off |
| Switch to results tab | check, child of previous, disabled until it is on | `Switch to results tab after the query executes` | off |
| JSON as link | check | `Display JSON in text columns as Hyperlink` | on |
| group | label + rule | `Maximum Characters Retrieved` | |
| Non XML data | spin | `Non XML data:` | 65535 |
| XML data | drop-down (list not opened; TSDM: 1 MB, 2 MB, 5 MB, Unlimited †) | `XML data:` | 2 MB |

`Include column headers when saving the results grid` exists only in Tools ▸ Options. The
reference has no CSV-quoting option in this dialog; TSDM adds `Quote strings containing list
separators when saving .csv results` here (RS-002).

### Results ▸ Text
| Control | Type | Label (exact) | Default |
| --- | --- | --- | --- |
| Output format | drop-down, right-aligned (list not opened; TSDM: Column aligned, Comma delimited, Tab delimited, Space delimited, Custom delimiter †) | `Output format:` | Column aligned |
| Custom delimiter | 1-char text box, enabled only for Custom | `Custom delimiter:` | empty, disabled |
| Headers | check | `Include column headers in the result set` | on |
| Include query | check | `Include the query in the result set` | off |
| Scroll | check | `Scroll as results are received` | on |
| Right align | check | `Right align numeric values` | off |
| Discard | check | `Discard results after query executes` | off |
| Messages tab | check | `Display status messages in a separate tab` | off |
| Separate tab | check | `Display results in a separate tab` | off |
| Switch to results tab | check, child of previous | `Switch to results tab after the query executes` | off |
| Max chars per column | spin, right-aligned, 30–8192 | `Maximum number of characters displayed in each column:` | 256 |

### Results ▸ Multiserver
A property grid (no `Reset to Default`), category `Misc`: `InsertLoginNameColumn` False,
`InsertServerNameColumn` True, `MergeResults` True, with a description pane. TSDM fills the
description pane with the matching Tools ▸ Options description. The values start from Tools ▸
Options ▸ Query Results ▸ Multiserver Results, and each row's Reset goes back to that default.
They apply only to P2-004 multi-server queries (P2-004 §7 rule 7):
- `InsertServerNameColumn` adds a leading `Server Name` column.
- `InsertLoginNameColumn` adds a `Login Name` column after it †.
- `MergeResults` combines the n-th result set of every server into one grid, in server order. Sets
  whose columns differ (name or count, case-insensitive) stay in separate grids, one per column
  layout †.
- With `MergeResults` off, each server's result sets are shown separately, grouped by server.
## 6. Menus & context menus
None. Opened from: Query ▸ Query Options..., editor context menu ▸ Query Options..., SQL Editor
toolbar button; the defaults version from Tools ▸ Options ▸ Query Execution / Query Results
(DLG-010).

## 7. Behavior
1. The dialog edits the **active editor only**; values start from the Tools ▸ Options defaults
   captured when that editor was created.
2. OK applies immediately: changed SET options are sent to the session (only the ones that
   changed); client-side settings (separator, time-out, result formatting) take effect on the
   next execution. Disabled while the editor is executing.
3. Cancel discards. Reset to Default resets the visible page to the Tools ▸ Options defaults.
4. Validation: empty batch separator → "Batch separator cannot be empty."; numeric fields clamp
   to their ranges.
5. Changing defaults in Tools ▸ Options affects editors opened afterwards, not existing ones.
6. NOEXEC / PARSEONLY on: executions return no results; the status bar still reports success.
7. "Disconnect after the query executes": the editor disconnects after each run (QE-005).
8. On every new connection of the editor (connect, change connection, reconnect) the full set is
   re-applied.

## 8. Keyboard shortcuts
Enter OK · Esc Cancel · Up/Down in the tree.

## 9. SQL it runs
At connect, one batch with the editor's settings, e.g.:

```sql
SET ROWCOUNT 0;
SET TEXTSIZE 2147483647;
SET NOCOUNT OFF;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET LOCK_TIMEOUT -1;
SET QUERY_GOVERNOR_COST_LIMIT 0;
SET DEADLOCK_PRIORITY NORMAL;
SET TRANSACTION ISOLATION LEVEL READ COMMITTED;
SET ANSI_NULLS ON;
SET ANSI_NULL_DFLT_ON ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CURSOR_CLOSE_ON_COMMIT OFF;
SET IMPLICIT_TRANSACTIONS OFF;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT OFF;
```
`SET STATISTICS TIME/IO`, `SHOWPLAN_TEXT`, `NOEXEC`, `PARSEONLY` are sent only when on.
Execution time-out and batch separator are client-side.

## 10. Linux adaptation
None.

## 11. Acceptance criteria
- [ ] The dialog shows the tree Execution (General, Advanced, ANSI) and Results (Grid, Text, Multiserver) and opens on Execution ▸ General.
- [ ] General shows SET ROWCOUNT 0, SET TEXTSIZE 2147483647, Execution time-out 0, Batch separator GO by default.
- [ ] Setting SET ROWCOUNT to 5 makes `SELECT * FROM sys.objects` return 5 rows in that editor only.
- [ ] Changing the batch separator to `RUN` makes `RUN` split batches and `GO` an ordinary (invalid) token.
- [ ] Turning on SET NOCOUNT removes the rows-affected lines from Messages.
- [ ] Turning on SET STATISTICS IO adds I/O lines to Messages.
- [ ] Reset to Default restores the page's defaults.
- [ ] Options changed here do not affect other open editors or new editors.
- [ ] Defaults changed in Tools ▸ Options apply to editors opened afterwards.
- [ ] The SQLCMD-mode, include-plan/statistics and save-prompt check boxes appear only in Tools ▸ Options; "Check for open transactions..." appears in both.
- [ ] Advanced shows SET XACT_ABORT ON and the two "Suppress …"/"Enable Parameterization …" rows; Grid has Retain CR/LF off and Display JSON … as Hyperlink on by default.

## 12. Dependencies
QE-001, QE-003, QE-006, RS-001, RS-003, DLG-010.

## 13. Sources
- Reference captures (version 22.12, 2026-11-16/17): `docs/reference-captures/options.md` D-QUERYOPTIONS (frame and every page: General, Advanced, ANSI, Grid, Text, Multiserver) and the Query Execution / Query Results option pages.
- https://learn.microsoft.com/ssms/menu-help/options-query-execution
- https://learn.microsoft.com/ssms/f1-help/database-engine-query-editor-sql-server-management-studio (Query Options entry points)
- https://learn.microsoft.com/sql/database-engine/configure-windows/server-properties-connections-page (names of default connection options)
- https://learn.microsoft.com/ssms/release-notes-22 (new default-plan/statistics settings)
