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
|   Connection elapsed time |          |
|   Connection encryption | Encrypted  |
|   Connection finish time |           |
|   Connection rows returned | 0       |
|   Connection start time |            |
|   Connection state     | Open        |
|   Display name         | srv01       |
|   Login name           | sa          |
|   Server name          | srv01       |
|   Server version       | 16.0.4135   |
|   Session Tracing ID   |             |
|   SPID                 | 57          |
|   TDS protocol version | 0x74000004  |
+--------------------------------------+
| Name                                 |   description pane: property name in bold,
| The name of the connection.          |   one-line description below
+--------------------------------------+
```

Categories and rows for a query connection, observed on the reference (version 22.12,
2026-11-19). The object-name drop-down was not shown with a single query connection; TSDM shows
it only when the active document has more than one selectable object. Descriptions are TSDM's
own wording of the same meaning. With a single query connection, TSDM fills the Connection Details
timing and row values with the same values as Aggregate Status, because the selected connection is the
only one. A disconnected editor that was connected before shows `Closed` with its last server and
login; an editor that was never connected shows an empty grid.

| Category | Property | Meaning (TSDM description) |
| --- | --- | --- |
| Aggregate Status | Connection failures | Servers that could not be connected. |
| Aggregate Status | Elapsed time | Time taken to run the command and process results from all servers. |
| Aggregate Status | Finish time | Date and time the last result was returned. |
| Aggregate Status | Name | Name of the connection. |
| Aggregate Status | Rows returned | Total rows returned from all servers. |
| Aggregate Status | Start time | Date and time the command started. |
| Aggregate Status | State | State of the connection. |
| Connection | Connection name | List of server connections; select one to see its details. |
| Connection Details | Connection elapsed time | Time taken to run the command and process results for the selected connection. |
| Connection Details | Connection encryption | Encryption status of the selected connection (observed value `Encrypted`). |
| Connection Details | Connection finish time | Date and time results were returned for the selected connection. |
| Connection Details | Connection rows returned | Rows returned by the selected connection. |
| Connection Details | Connection start time | Date and time the command started for the selected connection. |
| Connection Details | Connection state | State of the selected connection. |
| Connection Details | Display name | Display name of the selected connection. |
| Connection Details | Login name | Login of the selected connection. |
| Connection Details | Server name | Server of the selected connection. |
| Connection Details | Server version | Engine version of the selected connection. |
| Connection Details | Session Tracing ID | Tracing ID of the current session (Azure SQL Database only). |
| Connection Details | SPID | Server process ID of the selected connection. |
| Connection Details | TDS protocol version | TDS protocol version, in hexadecimal. |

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
Right-click in the grid (observed 2026-11-19):
1. Reset (disabled unless the property is writable and has a default)
2. Commands (check item, off). TSDM omits it: no TSDM object offers commands in this window.
3. Description (check item, on; toggles the description pane)

There is no Copy item. TSDM keeps Ctrl+C on the selected row's value as a keyboard-only action.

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
connect time: `@@SPID`, `SERVERPROPERTY('ProductVersion')` and `SERVERPROPERTY('EngineEdition')`
(to show the Session Tracing ID, the client connection ID, only on Azure SQL Database) in the login
query, then `encrypt_option` and `protocol_version` from `sys.dm_exec_connections` for the session's
own connection. `CONNECTIONPROPERTY` does not expose either value. The DMV needs VIEW SERVER STATE
(VIEW DATABASE STATE on Azure SQL Database); without it, Encrypted and TDS version stay empty.

## 10. Linux adaptation
None.

## 11. Acceptance criteria
- [ ] F4 opens the Properties window docked right.
- [ ] With a connected query editor active, the grid shows the three categories and 21 rows of the §4 table in that order.
- [ ] After executing a query returning 4 rows, `Rows returned` shows 4 and `Elapsed time` is non-empty.
- [ ] Switching between Categorized and Alphabetical re-sorts without losing the selected property.
- [ ] Unchecking Description hides the description pane; the setting persists.
- [ ] Read-only values are gray and cannot be edited; Ctrl+C copies the selected value.
- [ ] Activating a document with no properties shows an empty grid, not stale values.

## 12. Dependencies
SH-006, QE-001, QE-005.

## 13. Sources
- https://learn.microsoft.com/ssms/menu-help/properties-window-f1-help-management-studio
- https://learn.microsoft.com/ssms/properties-window-management-studio
- https://learn.microsoft.com/ssms/property-pages-in-sql-server-management-studio
- https://learn.microsoft.com/ssms/scripting/use-the-properties-window-in-management-studio
- https://learn.microsoft.com/ssms/tutorials/ssms-configuration (current connection properties, screenshot `properties.png`)
