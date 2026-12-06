# QE-006 Result panes and destinations

## 1. ID & name
`QE-006` Result panes and destinations

## 2. Purpose
Defines the lower half of the query editor: which tabs exist for each result destination (grid,
text, file), how multiple result sets are laid out, and the Client Statistics tab.

## 3. Phase / Priority
Phase 1. Priority: must for Results to Grid with Messages and multiple result sets, and Results
to Text. Should for Results to File and Client Statistics.

## 4. Layout

### Results to Grid (default; from the reference screenshot)
```
| ▦ Results | 🗎 Messages |
+----+------------+---------+-----------+----------------------------+
|    | CustomerId | Name    | Location  | Email                      |  result set 1
| 1  | 1          | Orlando | Australia | NULL                       |
| 2  | 2          | Keith   | India     | keith0@adventure-works.com |
+----+------------+---------+-----------+----------------------------+
|════════════════════════ splitter ═══════════════════════════════════|
|    | Total |                                                         |  result set 2
| 1  | 4     |                                                         |
+----+-------+---------------------------------------------------------+
```

### Results to Text
```
| 🗎 Results | 🗎 Messages |        (Messages tab only if the option to separate them is on)
| CustomerId Name     Location
| ----------- -------- ---------
| 1           Orlando  Australia
|
| (1 row affected)
|
| Completion time: 2026-11-15T14:02:11.1234567-03:00
```

### Tab order (left to right; tabs appear only when they have content)
`Results` · `Messages` · `Client Statistics` · `Execution plan` (P2-001) · `Live Query
Statistics` (P2-001). Tabs are at the **top left** of the results pane, each with a small icon (grid icon for
Results, page icon for Messages), 18 px high (G-Q1). The option to place them at the bottom †
was not found in version 22.12 Options; TSDM omits it.

## 5. Controls

| Control | Type | Label | Visible when | Behavior |
| --- | --- | --- | --- | --- |
| Results tab | tab | `Results` | at least one result set (grid mode); always in text mode | Grid mode: vertical stack of grids (RS-001). Text mode: one read-only text view (RS-003). |
| Messages tab | tab | `Messages` | grid mode: always after a run; text mode: only with "Display results in a separate tab" on | RS-004. |
| Client Statistics tab | tab | `Client Statistics` | Include Client Statistics was on for a run | Table below. |
| Inter-grid splitters | horizontal drag bars | — | ≥2 result sets | Resize neighbouring grids. |
| Result destination | radio (toolbar/menu) | Results to Text / Grid / File | — | Applies to the next execution. |

## 6. Menus & context menus
- Grid: RS-001/RS-002.
- Text results and Messages: `Copy` (Ctrl+C), `Select All` (Ctrl+A), `---`, `Save Results As...`,
  `---`, `Page Setup...`, `Print...` (the reference shows the text editor's editing items too;
  RS-004 §6).
- Query ▸ Results To ▸ and editor context menu ▸ Results To ▸: `Results to Text` (Ctrl+T),
  `Results to Grid` (Ctrl+D), `Results to File` (Ctrl+Shift+F).

## 7. Behavior

### Destination (documented)
1. **Grid** (default): each result set gets its own grid in the Results tab.
2. **Text**: result sets and messages are written, in arrival order, into one text view.
3. **File**: at execution start a Save Results dialog asks for a file (RS-003); output in text
   format goes to the file; the pane shows only messages.
4. The default destination for new editors is the option **Default destination for results**
   in DLG-010 ▸ Query Results ▸ SQL Server ▸ General (documented on the live query-results page),
   values Results to grids / Results to text / Results to file. The same page holds **Query
   results directory**, the default folder for Results to File and for Save Results As
   (documented). Text formatting (column separator, maximum column width) is on Query Results ▸
   SQL Server ▸ Results to Text (documented).
5. Changing destination never converts results already displayed.

### Multiple result sets (grid mode)
1. Grids are stacked top to bottom in arrival order, across all batches of the run. (The live
   page says each result set appears "in its own grid"; screenshots of multi-result runs show
   stacked grids in one Results tab.)
2. Layout rule (G-Q2-RESULT: three sets on a 300 px pane got ≈ 120 px each): with 1 result set
   it fills the tab. With n > 1, each grid gets
   `max(120 px, available / n)`; when the sum exceeds the tab height the tab scrolls vertically
   and each grid keeps its own scrollbars. Splitters adjust individual heights.
3. A result set with zero rows still shows its column headers.
4. No built-in cap on the number of result sets; after 100 †, a notice in Messages says further
   result sets are discarded: `The query has exceeded the maximum number of result sets that can
   be displayed in the results grid. Only the first 100 result sets are displayed in the grid.`

### Which tab is active after a run (G-Q1 … G-Q6)
| Situation | Active tab |
| --- | --- |
| While executing | Messages (already shown, empty until messages arrive); Results appears with the first result set |
| Grid mode, ≥1 result set, no error | Results |
| Grid mode, no result set (DML, DDL, PRINT only) | Messages; no Results tab is shown |
| Any error and no result set | Messages; no Results tab |
| Any error with result sets | **Messages** (G-Q4-ERRORS) |
| Cancelled | Messages; previously displayed grids remain available in Results (G-Q6-CANCELLED-AFTER-RESULT). With no displayed result set, only Messages is shown (G-Q6-CANCELLED). |
| Text mode | Results (the only tab) |
| Parse | Messages |

"Switch to results tab after the query executes" (default off) applies only with "Display
results in a separate tab".

### Streaming
Rows appear while the query runs: the grid appends in chunks (every 200 ms or 500 rows †) and
the row counter in the status bar increases. The user can scroll and select during streaming.

### Show/hide
Ctrl+R toggles the whole pane; the splitter position is remembered per editor. F6 moves focus
editor → results → editor.

### Client Statistics (documented purpose: query, network packet and elapsed time statistics)
One column per trial (most recent run first, up to 10 †) plus an `Average` column; arrows show
change against the previous trial †.

TSDM collects one trial per measured execution across its batches, including `GO` repetitions.
Parse and canceled executions add no trial. Each editor keeps its own history through subsequent
executions, including when collection is off. **Include Client Statistics** toggles collection
for that editor. New editors use **Include client statistics by default** from Options.

| Section | Rows |
| --- | --- |
| Query Profile Statistics | Number of INSERT, DELETE and UPDATE statements; Rows affected by INSERT, DELETE, or UPDATE statements; Number of SELECT statements; Rows returned by SELECT statements; Number of transactions |
| Network Statistics | Number of server roundtrips; TDS packets sent from client; TDS packets received from server; Bytes sent from client; Bytes received from server |
| Time Statistics | Client processing time; Total execution time; Wait time on server replies |

Row labels are `UNSPECIFIED (OQ-044)` best guess. **Query ▸ Reset Client Statistics** clears the
editor's trials and hides the tab. Like the M-QUERY-QE capture, it's enabled whenever the editor
is idle, even before the first trial and after a reset.

### Memory protection
Grid data is held in a disk-backed row store (temp file under `$XDG_CACHE_HOME/tsdm/results/`,
or `$TMPDIR/tsdm/` when the cache directory cannot be used), so large results do not exhaust
memory; the file is deleted when the results are cleared or the tab closes. One store holds one
result set. Memory holds only a sparse page index, the page being written and a cache of decoded
pages capped at 8 MiB, so the memory a result needs does not grow with its row count. The bound
tested for a 1,000,000-row, 20-column result is 32 MiB of retained managed memory and 256 MiB
of process resident-set growth while streaming and scrolling to the end.

### Clearing
Results are cleared at the start of each execution (QE-003) and when the tab closes. There is no
"keep results" option in phase 1.

## 8. Keyboard shortcuts
Ctrl+D / Ctrl+T / Ctrl+Shift+F destination · Ctrl+R show/hide pane · F6 / Shift+F6 switch pane ·
Ctrl+PageDown / Ctrl+PageUp † next/previous results tab · Shift+Alt+S client statistics.

## 9. SQL it runs
None of its own. Client statistics are computed from SqlClient provider counters. Time values
are in milliseconds, and client processing time is total driver execution time minus server wait time.

## 10. Linux adaptation
Temp files honor `$XDG_CACHE_HOME` and `$TMPDIR`; they are created with mode 0600.

## 11. Acceptance criteria
- [ ] By default a SELECT shows a `Results` tab with a grid and a `Messages` tab, tabs at the top of the pane.
- [ ] A batch with two SELECTs shows two grids stacked vertically with a draggable splitter between them.
- [ ] A SELECT returning no rows shows a grid with headers only.
- [ ] An UPDATE alone shows only the Messages tab, active, with the rows-affected line.
- [ ] Switching to Results to Text and executing shows column headers, a dashed underline row, data rows and the row-count line in one text view.
- [ ] Switching destination does not alter results already on screen.
- [ ] Results to File prompts for a file at execution time and writes the text output there.
- [ ] Ctrl+R hides and restores the pane at its previous height.
- [ ] With Include Client Statistics on, a `Client Statistics` tab appears with one column per run and an Average column.
- [ ] A 1,000,000-row result can be scrolled to the end without the process exceeding a bounded memory budget.
- [ ] Rows appear progressively during a long-running SELECT.

## 12. Dependencies
QE-001, QE-003, RS-001, RS-002, RS-003, RS-004, DLG-010.

## 13. Sources
- Reference captures (version 22.12): `docs/reference-captures/results-grid.md` G-Q1-RESULT-LEFT, G-Q2-RESULT, G-Q3-EXECUTING, G-Q4-ERRORS, G-Q5-SYNTAX, G-Q6-CANCELLED, G-TEXT-RESULT, G-MSG-CTX; `options.md` Query Results ▸ Results to Grid.
- Client Statistics commands and default: `menus.md` M-QUERY-QE, `context-menus.md` C-QE-TEXT, and `options.md` Query Execution ▸ SQL Server ▸ General.
- https://learn.microsoft.com/en-us/dotnet/framework/data/adonet/sql/provider-statistics-for-sql-server
- https://learn.microsoft.com/ssms/f1-help/database-engine-query-editor-sql-server-management-studio (results to text/grid/file, client statistics)
- https://learn.microsoft.com/ssms/quickstarts/ssms-connect-query-sql-server (screenshots `query-results.png`, `results.png`)
- https://learn.microsoft.com/ssms/menu-help/options-environment-fonts-and-colors-page (Grid Results, Text Results display items)
- https://learn.microsoft.com/ssms/sql-server-management-studio-keyboard-shortcuts
- https://learn.microsoft.com/ssms/quickstarts/work-with-query-results (destinations, options, file formats)
