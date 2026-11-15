# OE-008 Object Explorer Details

## 1. ID & name
`OE-008` Object Explorer Details (OED)

## 2. Purpose
A document window that lists the children of the current Object Explorer node in a sortable,
multi-select grid with configurable columns, a property pane for the selection, and object
search.

## 3. Phase / Priority
Phase 1. Priority: should. (Multi-select scripting and delete depend on it; object search is
could.)

## 4. Layout
Document tab titled `Object Explorer Details`, opened with F7. Based on the reference
screenshot:

```
| Object Explorer Details  X |
+-------------------------------------------------------------------------------+
| ◀ Back  Forward ▶ | ⬆ | ⇄ | ▽ | ⟳ |            Search: [                    ] |  toolbar
+-------------------------------------------------------------------------------+
| srv01 (SQL Server 16.0.4135 - sa)\Databases                                    |  path bar (read-only)
+----------------------------+---------------------+-------------+--------------+
| Name                     ▲ | Policy Health State | Owner       | Date Created |  column headers
+----------------------------+---------------------+-------------+--------------+
| 📁 System Databases        |                     |             |              |
| 📁 Database Snapshots      |                     |             |              |
| 🛢 Archive                 |                     | sa          | 02/01/2025   |
| 🛢 Sales                   |                     | sa          | 14/03/2024   |
+----------------------------+---------------------+-------------+--------------+
| ═══════════════════════════ splitter ═══════════════════════════════════════ |
| 🛢 Sales                                                              [copy] |  property pane
|   Date Created: 14/03/2024 09:12     Recovery Model: Full                    |
|   Owner:        sa                   Compatibility Level: 160                |
|   Collation:    SQL_Latin1_General_CP1_CI_AS        Size (MB): 512.00        |
+-------------------------------------------------------------------------------+
```

## 5. Controls

| Control | Type | Label / tooltip | Default | Enabled when | Behavior |
| --- | --- | --- | --- | --- | --- |
| Back | button with text | `Back` | disabled | history has a previous view | Shows the previous view; if it was a search result, the search is re-run (documented). |
| Forward | button with text | `Forward` | disabled | after Back | Next view. |
| Up | button | `Up` | — | not at a server root | Moves to the parent node. |
| Synchronize | button | `Synchronize` | — | a row is selected | Selects the selected row's object in the Object Explorer tree and focuses the tree. |
| Filter | button | `Filter` | disabled | current folder supports filtering | OE-005 dialog for the current folder. |
| Refresh | button | `Refresh` | — | always | Reloads the list. |
| Search | text box, 250 px | `Search:` | empty | connected | Enter runs an object search (section 7). |
| Path bar | read-only text | — | current node path with `\` separators | — | Selectable for copy. |
| List | multi-select grid | — | — | — | One row per child node. |
| Splitter | horizontal drag bar | — | property pane 90 px | — | Resizable; focusable with Tab then Up/Down. |
| Property pane | read-only name/value layout in 1–3 columns | — | — | — | Section 7. |
| Copy | icon button in the pane | `Copy` | — | text selected in pane | Copies the selected property text. |

### Columns
Right-click a column header to tick/untick columns (documented). Selections persist across
folders of the same type and across restarts, per user. Defaults † (`UNSPECIFIED (OQ-016)`):

| Folder | Default columns | Additional selectable columns |
| --- | --- | --- |
| Server root, generic folders | Name | — |
| Databases | Name, Owner, Date Created | Recovery Model, Compatibility Level, Collation, Size (MB), Space Available (MB), Status, Last Backup Date, Last Log Backup Date, Read-Only, ID |
| Tables | Name, Schema, Create Date | Row Count, Data Space Used (KB), Index Space Used (KB), Owner, Is Temporal, Partitioned, ID |
| Views, Procedures, Functions | Name, Schema, Create Date | Date Last Modified, Owner, Encrypted, Schema Bound, ID |
| Columns | Name, Data Type, Length, Allow Nulls | Precision, Scale, Identity, Computed, Collation, Default |
| Indexes | Name, Type, Unique | Fill Factor, Disabled, Filegroup |
| Logins | Name, Login Type, Create Date | Default Database, Disabled, Date Last Modified |
| Users | Name, User Type, Create Date | Login Name, Default Schema |

The reference's `Policy Health State` column is not carried over (policy management is out of
scope). The source warns that showing every column for Databases can slow rendering; TSDM loads
optional columns only when they are visible.

## 6. Menus & context menus
- **Column header:** check list of available columns; `Reset View` † at the end restores
  defaults and sort.
- **Row(s):** the same context menu as the equivalent Object Explorer node (OE-004). With
  several rows selected, only commands that support multiple objects remain: `Script <Type> as ▸`
  and `Delete` (the screenshot shows exactly these two for several selected databases), plus
  `Refresh`.
- **Property pane:** `Copy` (Ctrl+C), `Copy with Names` † (Ctrl+Shift+C), `Copy All`,
  `Copy All with Names`.

## 7. Behavior
1. **Following the tree.** While OED is open, selecting a node in Object Explorer shows that
   node's children in OED. Selecting a leaf shows its parent folder with the leaf selected †.
2. **Navigation.** Double-click (or Enter) on a folder or expandable object navigates into it
   and adds a history entry. On a leaf object it runs that object's default action (OE-004).
3. **Sorting.** Click a header to sort ascending, again for descending; an arrow shows the
   direction. Folders always sort before objects. Sort choice persists per folder type and
   across restarts (documented).
4. **Selection.** Click, Ctrl+click, Shift+click, Ctrl+A. Ctrl+C copies the displayed text of
   selected rows (visible columns, tab-separated, one row per line).
5. **Property pane.** One row selected → its details (a fixed set per type, superset of the
   optional columns). Several rows → only the text `<n> items selected` (documented: only the
   count). None → the current folder's summary (`<n> Items`).
   Keyboard in the pane: Up/Down move between properties; typing a letter jumps to the next
   property starting with it; Left/Right move between property columns; long values show a
   tooltip.
6. **Search.** Enter in the search box searches object names within the scope of the current
   tree focus: a database → that database; the Databases folder or the server → all accessible
   databases (documented). `%` and `_` act as wildcards (`dm_os%counters`); text without
   wildcards matches as "contains" †. Results replace the list, with columns Name, Schema, Type,
   Database †, and the path bar shows `Search Results: <text>`. A progress bar and a Stop
   affordance (Esc) are shown; the source warns that large scopes are slow. Back returns to the
   previous view. Double-click on a result synchronizes the tree to it.
7. **Multi-object actions.** Script As concatenates scripts (OE-006 §7.3). Delete opens DLG-011
   listing all selected objects.
8. **Dates** are formatted with the locale in effect when TSDM started (documented behavior).
9. **Refresh** reloads the current view and keeps the selection by object identity.
10. **Limits.** Same handling as OE-001 for very large folders; the grid is virtualized.

## 8. Keyboard shortcuts
| Action | Shortcut |
| --- | --- |
| Open / focus OED | F7 |
| Back / Forward | Alt+Left / Alt+Right † |
| Up | Backspace † |
| Toggle list ↔ property pane | F6 |
| Resize splitter | Tab to splitter, Up/Down |
| Copy property value / name+value | Ctrl+C / Ctrl+Shift+C |
| Refresh | F5 |
| Default action | Enter |
| Delete | Del |
| Focus search box | Ctrl+E † |

## 9. SQL it runs
- List queries: the OE-002 §9 folder queries extended with the visible optional columns (for
  example table row counts from `sys.dm_db_partition_stats`, database sizes from
  `sys.master_files`, last backup from `msdb.dbo.backupset`).
- Search, per database in scope:
```sql
SELECT o.name, SCHEMA_NAME(o.schema_id) AS schema_name, o.type_desc, DB_NAME() AS database_name
FROM sys.all_objects AS o
WHERE o.name LIKE @pattern ESCAPE N'\'
ORDER BY o.name;
```

## 10. Linux adaptation
Date formatting follows `LC_TIME`.

## 11. Acceptance criteria
- [ ] F7 opens a tab named `Object Explorer Details` showing the children of the node selected in Object Explorer.
- [ ] Selecting another tree node updates the list and the path bar.
- [ ] Clicking the Name header toggles ascending/descending sort; the choice survives a restart.
- [ ] Right-clicking a header allows adding the Row Count column to Tables; the choice survives a restart.
- [ ] Ctrl+click selects several tables; the context menu then offers Script Table as and Delete.
- [ ] Script Table as ▸ CREATE To ▸ New Query Editor Window with three tables selected opens one editor containing three CREATE TABLE scripts.
- [ ] With several rows selected the property pane shows only the count.
- [ ] Synchronize selects the row's object in the Object Explorer tree.
- [ ] Back returns to the previous folder; Forward goes forward again; Up goes to the parent.
- [ ] Searching `dm_os%counters` with a database selected lists matching system views of that database.
- [ ] Ctrl+C in the property pane copies the value; Ctrl+Shift+C copies name and value separated by a tab.

## 12. Dependencies
OE-001, OE-002, OE-003, OE-004, OE-005, OE-006, DLG-011, SH-006.

## 13. Sources
- https://learn.microsoft.com/ssms/object/object-explorer-details-pane
- https://learn.microsoft.com/ssms/scripting/generate-scripts-sql-server-management-studio (multi-object scripting from details)
- https://learn.microsoft.com/ssms/tutorials/ssms-configuration (screenshot `objectexplorerdetails.png`)
- https://learn.microsoft.com/ssms/sql-server-management-studio-keyboard-shortcuts (F7, F6, splitter keys)
