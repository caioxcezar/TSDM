# SH-008 Properties window

## 1. ID & name
`SH-008` Properties window

## 2. Purpose
A tool window that shows read-mostly properties of whatever is selected: the current query
connection, a plan operator, a designer column, a file in a project. It also defines the reusable
**property grid** control used by several dialogs.

## 3. Phase / Priority
Phase 1. Priority: should (the property grid control itself is must, because DLG-003, DLG-004,
DLG-008 and DLG-009 use it).

## 4. Layout
Tool window, default docked right, 300 px wide, hidden until F4.

```
+--------------------------------------+
| Properties                    ▾ 📌 X |
+--------------------------------------+
| [Current connection parameters    ▾] |   object name drop-down
| [▤ Categorized] [A↓ Alphabetical]    |   two toggle buttons (radio)
+--------------------------------------+
| ⊟ Aggregate Status                   |   category row (bold, collapsible)
|   Connection failures  |             |
|   Elapsed time         | 00:00:00.123|
|   Finish time          | 14:02:11    |
|   Name                 | srv01       |
|   Rows returned        | 4           |
|   Start time           | 14:02:11    |
|   State                | Open        |
| ⊟ Connection                         |
|   Connection name      | srv01 (sa)  |
| ⊟ Connection Details                 |
|   Display name         | srv01       |
|   Login name           | sa          |
|   Server name          | srv01       |
|   Server version       | 16.0.4135   |
|   Session Tracing ID   |             |
|   SPID                 | 57          |
+--------------------------------------+
| Name                                 |   description pane: property name in bold,
| The name of the connection.          |   one-line description below
+--------------------------------------+
```

The category and property names for a query connection are `UNSPECIFIED (OQ-043)` best guesses;
the source says only that the window shows items such as server name, start time of the last
query and rows returned.

## 5. Controls

| Control | Type | Label | Default | Enabled when | Behavior |
| --- | --- | --- | --- | --- | --- |
| Object name | drop-down | selected object's display name | current selection | >1 selectable object | Lists objects of the active editor/designer; choosing one shows its properties. |
| Categorized | toggle button | tooltip `Categorized` | on | always | Groups rows under category headers sorted A–Z; each header has a +/- expander. |
| Alphabetical | toggle button | tooltip `Alphabetical` | off | always | Flat list sorted by property name. |
| Grid | two-column property grid | — | — | — | Left: name. Right: value. Read-only rows are gray. Splitter between columns is draggable. |
| Description pane | text panel, 60 px | — | visible | — | Shows name and description of the selected row. |

Editable value editors, when a property is writable: text box, drop-down list, check via
`True`/`False` drop-down, ellipsis button `...` opening a sub-dialog.

## 6. Menus & context menus
Right-click in the grid:
1. Reset † (enabled only for writable properties with a default)
2. ---
3. Description (check item; toggles the description pane; documented)
4. ---
5. Copy † (copies the value of the selected row)

## 7. Behavior
1. F4 or View ▸ Properties Window shows and focuses the window.
2. Content follows the active selection:
   - Query editor: connection properties, refreshed after each execution (elapsed time, rows
     returned, start/finish time) and after connect/disconnect.
   - Execution plan operator (P2-001): operator properties.
   - Table Designer column (DLG-008): table-level properties.
   - Solution Explorer item (P2-005): file properties.
   - Anything else: empty grid, object name drop-down blank.
3. Read-only properties are grayed but selectable so their value can be copied.
4. Expanded/collapsed state per category and the Categorized/Alphabetical choice persist.
5. Long values show a tooltip with the full text on hover.
6. The source notes that some values shown here (for example the database of a query) are
   read-only here and are changed elsewhere (toolbar).

## 8. Keyboard shortcuts
F4 show; Up/Down move rows; Left/Right or -/+ collapse/expand a category; Tab moves between name
and value columns; Ctrl+C copies the value; Alt+Down opens a drop-down editor.

## 9. SQL it runs
None. Connection properties come from client-side connection state and from values captured at
connect time (`@@SPID`, `SERVERPROPERTY('ProductVersion')`).

## 10. Linux adaptation
None.

## 11. Acceptance criteria
- [ ] F4 opens the Properties window docked right.
- [ ] With a connected query editor active, the grid shows server name, login name, SPID and server version.
- [ ] After executing a query returning 4 rows, `Rows returned` shows 4 and `Elapsed time` is non-empty.
- [ ] Switching between Categorized and Alphabetical re-sorts without losing the selected property.
- [ ] Unchecking Description hides the description pane; the setting persists.
- [ ] Read-only values are gray and cannot be edited but can be copied.
- [ ] Activating a document with no properties shows an empty grid, not stale values.

## 12. Dependencies
SH-006, QE-001, QE-005.

## 13. Sources
- https://learn.microsoft.com/ssms/menu-help/properties-window-f1-help-management-studio
- https://learn.microsoft.com/ssms/properties-window-management-studio
- https://learn.microsoft.com/ssms/property-pages-in-sql-server-management-studio
- https://learn.microsoft.com/ssms/scripting/use-the-properties-window-in-management-studio
- https://learn.microsoft.com/ssms/tutorials/ssms-configuration (current connection properties, screenshot `properties.png`)
