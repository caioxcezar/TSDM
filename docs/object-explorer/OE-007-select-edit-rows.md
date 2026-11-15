# OE-007 Select Top 1000 Rows and Edit Top 200 Rows

## 1. ID & name
`OE-007` Select Top `<n>` Rows / Edit Top `<n>` Rows

## 2. Purpose
Two table/view commands: one opens a query editor with a generated `SELECT TOP` and runs it; the
other opens an editable data grid bound to the first rows of the table.

## 3. Phase / Priority
Phase 1. Select Top: must. Edit Top: should (must for single-table edits with a primary key;
could for tables without a key).

## 4. Layout

### Select Top 1000 Rows
A normal query editor tab (QE-001) with generated text, executed immediately, results in the
grid.

### Edit Top 200 Rows
A document tab titled `<server>.<database> - <schema>.<table>` containing only a data grid:

```
| srv01.Sales - dbo.Customers  X |
+----+------------+----------+-----------+------------------------------+
|    | CustomerId | Name     | Location  | Email                        |
+----+------------+----------+-----------+------------------------------+
| ▶  | 1          | Orlando  | Australia | NULL                         |
|    | 2          | Keith    | India     | keith0@adventure-works.com   |
| ✎  | 3          | Donna!   | Germany   | donna0@adventure-works.com   |   row being edited (pencil)
|    | 4          | Janet    | United S… | janet1@adventure-works.com   |
| *  | NULL       | NULL     | NULL      | NULL                         |   new-row placeholder
+----+------------+----------+-----------+------------------------------+
| |◀ ◀ [ 3 ] of 4 ▶ ▶| ▶* ⏹ |  Cell is Modified.                          |   navigation strip
+-------------------------------------------------------------------------+
```

The source confirms the two commands, their default row counts and that the counts are options.
The editing grid's layout and rules are `UNSPECIFIED (OQ-015)` best guess.

## 5. Controls

### Edit grid
| Control | Type | Label | Default | Enabled when | Behavior |
| --- | --- | --- | --- | --- | --- |
| Row header | 24 px column | glyph | — | — | `▶` current row, `✎` row with uncommitted edits, `*` new-row placeholder, `!` red badge on a row whose last commit failed. Click selects the row. |
| Data cells | editable grid | column names as headers | — | column is updatable | See Behavior. Read-only cells (identity, computed, rowversion, non-updatable view columns) have a gray background. |
| First / Previous / Next / Last | buttons | `|◀ ◀ ▶ ▶|` | — | rows exist | Move the current row. |
| Position | text box + label | `[n] of <count>` | 1 | rows exist | Typing a number and Enter jumps to that row. |
| New row | button | `▶*` | — | table is insertable | Moves to the placeholder row. |
| Stop | button | `⏹` | disabled | rows still loading | Stops fetching. |
| Status text | label | — | empty | — | `Cell is Modified.`, `Cell is Read Only.`, `Row committed.` † |

## 6. Menus & context menus

### Edit grid context menu †
| # | Item | Shortcut | Enabled when |
| --- | --- | --- | --- |
| 1 | Execute SQL | Ctrl+R | always — re-runs the query and reloads the grid (asks to discard a pending row edit) |
| --- | | | |
| 2 | Cut | Ctrl+X | editable cell selected |
| 3 | Copy | Ctrl+C | selection |
| 4 | Paste | Ctrl+V | editable cell/rows selected |
| 5 | Delete | Del | whole row(s) selected via row header |
| --- | | | |
| 6 | Set to NULL † | Ctrl+0 | nullable editable cell |

The reference additionally exposes its graphical query designer panes here (Pane ▸ Diagram,
Criteria, SQL, Results). TSDM offers only one extra item at the end: `Edit Query Text...` †
(`could`), a small dialog with the SELECT text so the user can add a WHERE clause.

## 7. Behavior

### Select Top `<n>` Rows
1. `<n>` = option "Value for Select Top `<n>` Rows command" (default 1000). 0 means no TOP
   clause (all rows; the source calls this not recommended). The menu label shows the value;
   with 0 it reads `Select All Rows`.
2. Opens a new editor on the object's server and database, inserts the generated script, and
   executes it at once. The tab is unsaved and not marked modified.
3. Results go to the editor's default destination (grid unless changed in options).
4. Errors appear in the Messages tab like any query.

### Edit Top `<n>` Rows
1. `<n>` = option "Value for Edit Top `<n>` Rows command" (default 200); 0 = all rows.
2. Opens the grid tab on a **dedicated connection** and loads rows asynchronously.
3. **Editing a cell.** Typing or F2 starts editing; the row header shows the pencil. Esc once
   reverts the cell, twice reverts the whole row.
4. **Commit.** Leaving the row (arrow, click, Tab past the last cell, closing the tab) sends one
   statement for that row. Success → the row is re-read from the server (to show defaults,
   computed values, trigger effects). Failure → error box with the server message; the row stays
   in edit mode with the `!` badge; the user fixes it or presses Esc to revert.
5. **Insert.** Typing in the `*` row creates a pending row; leaving it sends an INSERT. Columns
   left untouched are omitted from the column list so defaults apply. Identity value is fetched
   back.
6. **Delete.** Select rows by header, press Del → confirmation "You are about to delete `<k>`
   row(s). If you click Yes, you won't be able to undo these changes." Yes/No. One DELETE per row
   inside a single transaction.
7. **NULL.** NULL shows as the word `NULL` in italics (documented: italics distinguish a null
   from a string). Typing `NULL` in capital letters into a cell enters a null value
   (documented); Ctrl+0 does the same. To store the literal text NULL the user types it in a
   different case or edits it in the query editor †.
8. **Type handling.** Strings longer than the cell show with an ellipsis and edit in a popup
   editor for text over 256 chars or containing line breaks. `varbinary`/`image` show as
   `<Binary data>` and are read-only. `xml`, `geography`, `geometry`, `hierarchyid`,
   `sql_variant` are read-only †. `bit` accepts True/False/1/0. Dates use ISO format on send.
9. **Row identity.** Updates and deletes locate the row by primary key; without a primary key,
   by a unique index; without either, by comparing all comparable original column values. If the
   statement affects 0 rows: "Data has changed since the Results pane was last retrieved… No
   row was updated." If it would affect more than 1 row: the change is rolled back with "The
   row values updated or deleted either do not make the row unique or they alter multiple rows
   (`<k>` rows)." (messages in TSDM's own wording).
10. **Views.** Enabled for views; non-updatable views fail on commit with the server error.
11. **Closing** with a pending row edit asks: "Save changes to the current row?" Yes/No/Cancel †.
12. **No transactions across rows**: each row commit is its own autocommit statement.
13. Sorting and filtering in this grid are not available; the query has no ORDER BY, so row
    order is whatever the engine returns.

## 8. Keyboard shortcuts
| Action | Shortcut |
| --- | --- |
| Edit cell | F2 or start typing |
| Cancel cell / row edit | Esc / Esc Esc |
| Next / previous cell | Tab / Shift+Tab |
| Commit row | move to another row (Up/Down/Enter †) |
| Set cell to NULL | Ctrl+0 |
| Delete selected rows | Del |
| Reload | Ctrl+R |
| Copy | Ctrl+C |

## 9. SQL it runs

**Select Top** (generated script; header comment wording is TSDM's own):
```sql
/****** Script for Select Top Rows command ******/
SELECT TOP (1000) [CustomerId]
      ,[Name]
      ,[Location]
      ,[Email]
  FROM [Sales].[dbo].[Customers]
```
Three-part name; all columns listed explicitly in ordinal order.

**Edit Top — load:** `SELECT TOP (200) <all columns> FROM [dbo].[Customers]`, plus key discovery
from `sys.indexes`/`sys.index_columns` and column flags from `sys.columns`.

**Update (key-based, parameterized):**
```sql
UPDATE TOP (2) [dbo].[Customers] SET [Name] = @p1 WHERE [CustomerId] = @k1;
SELECT @@ROWCOUNT;
```
`TOP (2)` plus a row-count check inside a transaction detects the multi-row case; anything other
than exactly 1 row rolls back.

**Insert:** `INSERT INTO [dbo].[Customers] ([Name],[Location]) VALUES (@p1,@p2); SELECT SCOPE_IDENTITY();`

**Delete:** `DELETE TOP (2) FROM [dbo].[Customers] WHERE [CustomerId] = @k1;`

**Re-read after commit:** `SELECT <columns> FROM … WHERE <key> = @k`.

## 10. Linux adaptation
None.

## 11. Acceptance criteria
- [ ] Select Top 1000 Rows opens a new editor containing `SELECT TOP (1000)` with every column listed and the three-part table name, and shows results without further input.
- [ ] Setting the Select option to 0 produces a script with no TOP clause.
- [ ] Edit Top 200 Rows opens a grid tab titled `<server>.<database> - <schema>.<table>` with at most 200 rows and a `*` placeholder row.
- [ ] Changing a cell and moving to another row updates exactly that row on the server.
- [ ] Esc before leaving the row restores the original values and sends nothing.
- [ ] Typing into the `*` row and leaving it inserts a row; an identity column shows its generated value afterwards.
- [ ] Deleting two selected rows asks for confirmation and removes both.
- [ ] A constraint violation shows the server error and keeps the row in edit mode.
- [ ] Identity and computed columns cannot be edited.
- [ ] NULL cells display `NULL` in italics; typing `NULL` in capitals or pressing Ctrl+0 sets a nullable cell to NULL.
- [ ] Editing a row in a table with no key and duplicate rows is refused with the multi-row message and changes nothing.
- [ ] Closing the tab with a pending row edit prompts to save.

## 12. Dependencies
OE-004, QE-001, QE-003, RS-001, DLG-010.

## 13. Sources
- https://learn.microsoft.com/ssms/menu-help/options-sql-server-object-explorer-commands (Edit Top / Select Top values)
- https://learn.microsoft.com/ssms/menu-help/options-sql-server-object-explorer-scripting (Edit command scope)
- https://learn.microsoft.com/ssms/tutorials/scripting-ssms (screenshot `scripttable.png`: menu labels)
- https://learn.microsoft.com/ssms/visual-db-tools/edit-rows-in-the-results-pane-visual-database-tools (commit on leaving the row; typing NULL)
- https://learn.microsoft.com/ssms/visual-db-tools/rules-for-updating-results-visual-database-tools
- https://learn.microsoft.com/ssms/visual-db-tools/visual-database-tools
