# P2-001 Execution plans

## 1. ID & name
`P2-001` Execution plans (estimated, actual, viewer, compare, live statistics)

## 2. Purpose
Shows query plans graphically: request an estimated plan without running, capture the actual
plan with execution, inspect operators, save and open `.sqlplan` files, and compare two plans.

## 3. Phase / Priority
Phase 2. Priority: should (estimated/actual/viewer/save/open); could (compare, live query
statistics, missing-index hints).

## 4. Layout
An **Execution plan** tab in the results pane (after Messages), or a standalone document tab
when a `.sqlplan` file is opened.

```
| Results | Messages | Execution plan |
| Query 1: Query cost (relative to the batch): 100%                         |
| SELECT * FROM dbo.Customers c JOIN dbo.Orders o ON ...                    |
|                                                                           |
|  [SELECT] ◀── [Hash Match     ] ◀──┬── [Clustered Index Scan]             |
|  Cost: 0%     (Inner Join)         │    [Customers].[PK_Customers]        |
|               Cost: 45 %           │    Cost: 12 %                        |
|                                    └── [Index Seek (NonClustered)]        |
|                                         [Orders].[IX_Orders_Customer]     |
|                                         Cost: 43 %                    [+] |
```
- Flow is right to left; the root (statement) node is leftmost. Arrow thickness is proportional
  to the row count.
- One section per statement, each headed by its query text (elided) and relative batch cost.
- Each operator: icon (TSDM's own set; one per physical operator), name, logical operation in
  parentheses when different, object name, `Cost: n %`. Actual plans add actual row counts and
  elapsed time under the node †.
- Bottom-right `[+]` control: press and hold to show a miniature map for panning (documented).
- TSDM layout †: columns run right to left from the root. A parent sits on the row of its first
  child, and every leaf takes a new row, so subtrees stay in bands and boxes never overlap. Boxes
  are 150 × 96 px with 56 px between columns and 18 px between rows. An arrow leaves the child's
  left edge, bends halfway across the gap, and enters the parent's right edge with its head at the
  parent. Arrow thickness runs from 1 to 12 px on a log scale of the rows it carries (actual rows
  when present, otherwise estimated) relative to the statement's largest flow. Each operator renders
  an original 32×32 theme-aware SVG glyph selected from its physical operation (31 operator families
  covering scans, seeks, lookups, joins, aggregates, sorting, filtering, spools, parallelism and
  DML, plus a `generic` fallback for unrecognized operators; OQ-029). Actual plans add
  `<actual> of <estimated>` rows under the cost. The node's accessible
  name carries its one-line summary; hovering an operator or arrow shows the structured tooltip of
  §5, and selecting an operator (click or arrow keys) highlights it and populates the Properties
  window with categorized read-only properties (`Operation`, `Costs`, `Rows & Executions`,
  `Object & Predicates`, and `Warnings` when present), reverting to query connection properties
  when deselected, switching away from the Execution plan tab, or hiding the results pane.
- Zoom †: Zoom In / Zoom Out step by 25 % between 10 % and 400 %; Zoom to Fit fits the whole plan
  into the view, never above 100 %, and scrolls to the top left. A new plan opens at 100 %.
  Dragging the empty area (not an operator) pans within the scroll range. Custom Zoom... and the
  `[+]` miniature map are not offered yet.

## 5. Controls
| Control | Behavior |
| --- | --- |
| Operator node | Hover: tooltip with description and key properties (physical/logical operation, estimated and actual rows, estimated I/O, CPU, operator and subtree cost, row size, executions, predicate, object, output list). Click: selects it and fills the Properties window (documented). |
| Arrow | Hover tooltip: estimated/actual number of rows, row size, data size. |
| Warning badge | Yellow triangle on operators with plan warnings; details in tooltip. |
| Missing index banner † | Green text line above the plan when the plan has a missing-index suggestion; context menu `Missing Index Details...` opens the CREATE INDEX text in a new editor. |

## 6. Menus & context menus
Right-click on the plan (documented zoom items; others †):
`Save Execution Plan As...` · `Show Execution Plan XML...` · `Show Execution Plan in New Tab`
(version 22) · `Compare Showplan` · `---` · `Missing Index Details...` · `---` · `Zoom In` ·
`Zoom Out` · `Custom Zoom...` · `Zoom to Fit` · `---` · `Properties`.

## 7. Behavior
1. **Display Estimated Execution Plan** (Ctrl+L, toolbar, Query menu): sends the selection or
   whole text with plan-only mode on; nothing executes; the Execution plan tab becomes active.
   Requires SHOWPLAN permission (documented); errors go to Messages.
2. **Include Actual Execution Plan** (Ctrl+M toggle): subsequent executions return results plus
   one plan per statement.
3. **Live Query Statistics** (toggle, could): plan appears at start with per-operator progress,
   elapsed time and animated dashed arrows until the query finishes, then becomes the actual
   plan.
4. Navigation: scrollbars, drag on empty area to pan (documented), Ctrl+wheel zoom.
5. **Save**: writes the plan XML with extension `.sqlplan`. **Open**: File ▸ Open or drag a
   `.sqlplan` file; no connection needed.
6. **Show Execution Plan XML** opens the XML in a read-only text tab.
7. When a result cell contains showplan XML (from `SET SHOWPLAN_XML ON`), the grid shows it as a
   link that opens the graphical plan (documented).
8. **Compare Showplan**: choose a second `.sqlplan`; a new tab shows both plans split top/bottom
   (context menu `Toggle Splitter Orientation` → side by side); matching regions share a
   highlight color and pattern; clicking a region centers its counterpart; a Showplan Analysis
   pane lists differing properties (documented behavior).
9. Very large plans: virtualized rendering; nodes beyond 5,000 collapse by subtree †.

## 8. Keyboard shortcuts
Ctrl+L estimated plan · Ctrl+M include actual plan · arrow keys move between operators ·
Ctrl+ +/- zoom † · F4 Properties.

## 9. SQL it runs
- Estimated: `SET SHOWPLAN_XML ON;` → batches → `SET SHOWPLAN_XML OFF;`
- Actual: `SET STATISTICS XML ON;` before the batches, `OFF` after.
- Live: `SET STATISTICS PROFILE`-free polling of `sys.dm_exec_query_profiles` for the session on
  a second connection, every 500 ms.

## 10. Linux adaptation
None.

## 11. Acceptance criteria
- [ ] Ctrl+L shows an Execution plan tab without running the query (no rows returned, no data changed).
- [ ] With Include Actual Execution Plan on, executing shows results and a plan with actual row counts.
- [ ] Hovering an operator shows a tooltip with estimated rows and costs; clicking shows its properties in the Properties window.
- [ ] Zoom In, Zoom Out, Zoom to Fit and drag-panning work.
- [ ] A plan can be saved as `.sqlplan` and reopened without a connection.
- [ ] A batch with two statements shows two plan sections with relative costs summing to 100 %.
- [ ] Compare Showplan shows two plans with matching regions highlighted.

## 12. Dependencies
QE-003, QE-006, SH-008, SH-004.

## 13. Sources
- https://learn.microsoft.com/sql/relational-databases/performance/display-the-estimated-execution-plan
- https://learn.microsoft.com/sql/relational-databases/performance/display-an-actual-execution-plan
- https://learn.microsoft.com/sql/relational-databases/performance/display-and-save-execution-plans
- https://learn.microsoft.com/sql/relational-databases/performance/save-an-execution-plan-in-xml-format
- https://learn.microsoft.com/sql/relational-databases/performance/compare-execution-plans
- https://learn.microsoft.com/sql/relational-databases/performance/live-query-statistics
- https://learn.microsoft.com/ssms/f1-help/database-engine-query-editor-sql-server-management-studio
- https://learn.microsoft.com/ssms/release-notes-22
