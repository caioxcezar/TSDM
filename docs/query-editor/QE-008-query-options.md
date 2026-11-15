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
Modal dialog "Query Options", 640×440, tree on the left, page on the right.

```
+-- Query Options ------------------------------------------------------ [X] +
| ⊟ Execution        | Specify the maximum number of rows to return before  |
|     General        | the server stops processing your query.               |
|     Advanced       |   SET ROWCOUNT:           [0              ⇅]          |
|     ANSI           | Specify the maximum size of text and ntext data       |
| ⊟ Results          | returned from a SELECT statement.                     |
|     Grid           |   SET TEXTSIZE:           [2147483647     ⇅] bytes    |
|     Text           | An execution time-out of 0 indicates an unlimited     |
|                    | wait (no time-out).                                   |
|                    |   Execution time-out:     [0              ⇅] seconds  |
|                    | Specify a word or character that can be used to       |
|                    | separate batches.                                     |
|                    |   Batch separator:        [GO               ]         |
|                    |                                                       |
|                    |                              [ Reset to Default ]     |
+--------------------+-------------------------------------------------------+
|                                            [ OK ]  [ Cancel ]  [ Help ]    |
+----------------------------------------------------------------------------+
```

The Execution ▸ General page is documented. The Advanced, ANSI, Grid and Text pages are not in
the source snapshot: `UNSPECIFIED (OQ-017)`, best guess below (all rows † on those pages).

## 5. Controls

### Execution ▸ General (documented)
| Control | Type | Label | Default | Behavior |
| --- | --- | --- | --- | --- |
| SET ROWCOUNT | spin box | `SET ROWCOUNT:` | 0 | 0 = all rows. >0 stops each statement after that many rows. |
| SET TEXTSIZE | spin box | `SET TEXTSIZE:` … `bytes` | 2147483647 | Max bytes returned for large text types. Does not affect xml. |
| Execution time-out | spin box | `Execution time-out:` … `seconds` | 0 | 0 = wait forever. |
| Batch separator | text box | `Batch separator:` | `GO` | Word that splits batches (QE-003). Must be non-empty, no spaces. |
| By default, open new queries in SQLCMD mode | check box | same | off | Only on the Tools ▸ Options version of this page (documented). P2-008. |
| Prompt to save unsaved T-SQL query windows on close | check box | same | on | Only in Tools ▸ Options. QE-001. |
| Check for open transactions before closing T-SQL query windows | check box | same | on | Only in Tools ▸ Options. QE-001. |
| Reset to Default | button | `Reset to Default` | — | Resets this page. |

Version 22.10 added three more defaults on the Tools ▸ Options version: include actual execution
plan, include client statistics, include live query statistics by default (all off).

### Execution ▸ Advanced †
| Control | Type | Default |
| --- | --- | --- |
| SET NOCOUNT | check | off |
| SET NOEXEC | check | off |
| SET PARSEONLY | check | off |
| SET CONCAT_NULL_YIELDS_NULL | check | on |
| SET ARITHABORT | check | on |
| SET SHOWPLAN_TEXT | check | off |
| SET STATISTICS TIME | check | off |
| SET STATISTICS IO | check | off |
| SET TRANSACTION ISOLATION LEVEL | drop-down: READ COMMITTED, READ UNCOMMITTED, REPEATABLE READ, SERIALIZABLE, SNAPSHOT | READ COMMITTED |
| SET DEADLOCK_PRIORITY | drop-down: Normal, Low | Normal |
| SET LOCK_TIMEOUT | spin (ms) | -1 |
| SET QUERY_GOVERNOR_COST_LIMIT | spin | 0 |
| Suppress provider message headers | check | on |
| Disconnect after the query executes | check | off |
| Show completion time | check | on |

### Execution ▸ ANSI †
| Control | Default |
| --- | --- |
| SET ANSI_DEFAULTS (master check; sets the rest) | off (indeterminate when mixed) |
| SET QUOTED_IDENTIFIER | on |
| SET ANSI_NULL_DFLT_ON | on |
| SET IMPLICIT_TRANSACTIONS | off |
| SET CURSOR_CLOSE_ON_COMMIT | off |
| SET ANSI_PADDING | on |
| SET ANSI_WARNINGS | on |
| SET ANSI_NULLS | on |

### Results ▸ Grid †
| Control | Type | Default |
| --- | --- | --- |
| Include the query in the result set | check | off |
| Include column headers when copying or saving the results | check | off |
| Quote strings containing list separators when saving .csv results | check | off |
| Discard results after execution | check | off |
| Display results in a separate tab | check | off |
| Switch to results tab after the query executes | check (child of previous) | off |
| Retain CR/LF on copy or save | check | on |
| Maximum Characters Retrieved — Non XML data | spin | 65535 |
| Maximum Characters Retrieved — XML data | drop-down: 1 MB, 2 MB, 5 MB, Unlimited | 2 MB |

### Results ▸ Text †
| Control | Type | Default |
| --- | --- | --- |
| Output format | drop-down: Column aligned, Comma delimited, Tab delimited, Space delimited, Custom delimiter | Column aligned |
| Custom delimiter | 1-char text box, enabled for Custom | empty |
| Include column headers in the result set | check | on |
| Include the query in the result set | check | off |
| Scroll as results are received | check | on |
| Right align numeric values | check | off |
| Discard results after execution | check | off |
| Display results in a separate tab | check | off |
| Switch to results tab after the query executes | check | off |
| Maximum number of characters displayed in each column | spin, 30–8192 | 256 |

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
Enter OK · Esc Cancel · Up/Down in the tree · Ctrl+Tab next page †.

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
```
`SET STATISTICS TIME/IO`, `SHOWPLAN_TEXT`, `NOEXEC`, `PARSEONLY` are sent only when on.
Execution time-out and batch separator are client-side.

## 10. Linux adaptation
None.

## 11. Acceptance criteria
- [ ] The dialog shows the tree Execution (General, Advanced, ANSI) and Results (Grid, Text).
- [ ] General shows SET ROWCOUNT 0, SET TEXTSIZE 2147483647, Execution time-out 0, Batch separator GO by default.
- [ ] Setting SET ROWCOUNT to 5 makes `SELECT * FROM sys.objects` return 5 rows in that editor only.
- [ ] Changing the batch separator to `RUN` makes `RUN` split batches and `GO` an ordinary (invalid) token.
- [ ] Turning on SET NOCOUNT removes the rows-affected lines from Messages.
- [ ] Turning on SET STATISTICS IO adds I/O lines to Messages.
- [ ] Reset to Default restores the page's defaults.
- [ ] Options changed here do not affect other open editors or new editors.
- [ ] Defaults changed in Tools ▸ Options apply to editors opened afterwards.
- [ ] The three check boxes about SQLCMD mode, save prompt and open transactions appear only in Tools ▸ Options.

## 12. Dependencies
QE-001, QE-003, QE-006, RS-001, RS-003, DLG-010.

## 13. Sources
- https://learn.microsoft.com/ssms/menu-help/options-query-execution
- https://learn.microsoft.com/ssms/f1-help/database-engine-query-editor-sql-server-management-studio (Query Options entry points)
- https://learn.microsoft.com/sql/database-engine/configure-windows/server-properties-connections-page (names of default connection options)
- https://learn.microsoft.com/ssms/release-notes-22 (new default-plan/statistics settings)
