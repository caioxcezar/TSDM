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
| Back  Forward | ⬆ | ⇄ | ▽ | ⟳ |                 Search [                    ] |  toolbar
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
| Up | button | `Up (Alt+Up Arrow)` | — | not at a server root | Moves to the parent node. |
| Synchronize | button | `Synchronize (Alt+Down Arrow)` | — | a row is selected | Selects the selected row's object in the Object Explorer tree and focuses the tree. |
| Filter | button | `Filter` | disabled | current folder supports filtering | OE-005 dialog for the current folder. |
| Refresh | button | `Refresh (F5)` | — | always | Reloads the list. |

The reference also has `Group by schema` and `Show Policy Health State for all nodes` buttons
(W-OED); TSDM omits both (policy management is out of scope; grouping is not planned).
| Search | text box, 250 px | `Search` | empty | connected | Enter runs an object search (section 7). |
| Path bar | read-only text | — | current node path with `\` separators | — | Selectable for copy. |
| List | multi-select grid | — | — | — | One row per child node. |
| Splitter | horizontal drag bar | — | property pane 90 px | — | Resizable; focusable with Tab then Up/Down. |
| Property pane | read-only name/value layout in 1–3 columns | — | — | — | Section 7. |
| Copy | icon button in the pane | `Copy` | — | text selected in pane | Copies the selected property text. |

### Columns
Right-click a column header to tick/untick columns (documented). Selections persist across
folders of the same type and across restarts, per user. Defaults and optional columns follow the
reference capture C-OED-HEADER (2026-11-19), minus `Policy Health State`; `Name` is always shown
and cannot be unticked:

| Folder | Default columns | Additional selectable columns |
| --- | --- | --- |
| Server root, generic folders | Name | — |
| Databases | Name, Recovery Model, Compatibility Level, Collation, Owner, Containment Type | Date Created, ID, Last Backup Date, Last Log Backup Date, Size (MB), Space Available (KB), Data Space Used (KB), Index Space Used (KB), System Database, Read Only, Default File Group, Primary File Path, Case Sensitive, Ownership Chaining, Trustworthy Enabled, Broker Enabled, Full Text Enabled, Auto Close Enabled, Auto Shrink Enabled, Auto Create Statistics Enabled, Auto Update Statistics Enabled, ANSI NULL Default, ANSI NULL Enabled, ANSI Padding Enabled, ANSI Warnings Enabled, Arithabort Enabled, Quoted Identifiers, GUID |
| Tables | Name, Schema, Create Date | System Object, Row Count, Data Space Used (KB), Index Space Used (KB), File Group, Owner, Replicated, Memory Optimized, Durability, Is Partitioned, Has Compressed Partitions |
| Views | Name, Schema, Create Date, Owner | Date Last Modified, Encrypted |
| Stored Procedures (and Functions †) | Name, Schema, Create Date, Owner | Date Last Modified, Marked For Replication, Encrypted, System Object, Recompile, Natively Compiled, Schema Bound, Assembly Name, Class Name |
| Columns | Name | — |
| Indexes | Name | File Group, Fill Factor, Index Type, System Named, Unique, Space Used (KB), Memory Optimized, Is Partitioned, Has Compressed Partitions, Compression Delay |
| Logins | Name, Create Date | Default Database, Disabled, Locked, Password Expired, System Object, Login Type, Windows Login Access Type |
| Users | Name, Schema, Create Date | Login, Login Type, Date Last Modified, Default Schema |

The reference lists `Name` twice for Databases; TSDM lists it once. The reference's
Availability Group, Synchronization State, mirroring, mail host and memory-optimized database
columns are dropped (those features are out of scope). Column rows show the tree's node text, e.g.
`CustomerId (int, not null)` (OE-002).

The reference's `Policy Health State` column is not carried over (policy management is out of
scope). The source warns that showing every column for Databases can slow rendering; TSDM loads
optional columns only when they are visible.

## 6. Menus & context menus
- **Column header:** `Sort Ascending`, `Sort Descending`, separator, check list of available
  columns (`Name` checked and disabled), separator, `Reset View` (restores defaults and sort).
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
   Back, Forward, Up and navigating into a row also select the shown folder in the Object
   Explorer tree, expanding its ancestors, so the list keeps following the tree (TSDM behavior).
3. **Sorting.** Click a header to sort ascending, again for descending; an arrow shows the
   direction. Clicking another header sorts by it ascending. Folders always sort before objects
   and keep their tree order among themselves (TSDM behavior). Values sort by type (numbers and
   dates numerically, text case-insensitively, empty first). Unticking the sort column returns
   to Name ascending. Sort choice persists per folder type and across restarts (documented),
   together with the column choice, in the `objectExplorer.details.<folder type>` setting;
   Reset View removes it.
4. **Selection.** Click, Ctrl+click, Shift+click, Ctrl+A. Ctrl+C copies the displayed text of
   selected rows (visible columns, tab-separated, one row per line).
5. **Property pane.** One row selected → its details: the row's name as heading, then every
   column of the folder type except Name, in check-list order, as `Name: value` (dates with the
   time). Several rows → only the text `<n> items selected` (documented: only the count). None →
   the current folder's summary (its name and `<n> Items`). Copy copies the selected property's
   value; Copy with Names copies the name and value separated by a tab; Copy All and Copy All with
   Names copy every property, one per line.
   Keyboard in the pane: Up/Down move between properties; typing a letter jumps to the next
   property starting with it; Left/Right move between property columns; long values show a
   tooltip.
6. **Search.** Enter in the search box searches object names within the scope of the current
   tree focus: a database → that database; the Databases folder or the server → all accessible
   databases (documented). `%` and `_` act as wildcards (`%Customer%`); text without wildcards
   matches the whole name exactly (observed: `Customer` found only the table `Customer`, not
   `vCustomerOrders`). Results replace the list with columns `Name`, `Type`, `Schema`, `Path`,
   added as they are found. The path bar reads `Searching for '<text>' in database '<db>' ...`
   with a progress bar and `Stop` (Esc), then `Search for '<text>' in database '<db>' has been
   completed. <n> matches found.`; the bottom pane shows `Search Results` and `<n> Items`. TSDM
   writes Type as words (`Table`, `View`, `Stored Procedure`, `Function`, `Index`) and Path as
   the Object Explorer path (`srv01\Databases\Sales\Tables\dbo.Customer`) instead of the
   reference's provider path. Back returns to the previous view. Double-click on a result
   synchronizes the tree to it when the object has an available tree node (TSDM behavior; the
   reference did nothing on double-click). Stop keeps results already displayed. Refresh and
   returning to a search via Back or Forward run it again in its original scope.
7. **Multi-object actions.** Script As concatenates scripts (OE-006 §7.3). Delete opens DLG-011
   listing all selected objects.
8. **Dates** are formatted with the locale in effect when TSDM started (documented behavior);
   list cells show the short date.
9. **Refresh** reloads the current view and keeps the selection by object identity.
10. **Limits.** Same handling as OE-001 for very large folders; the grid is virtualized.

## 8. Keyboard shortcuts
| Action | Shortcut |
| --- | --- |
| Open / focus OED | F7 |
| Back / Forward | Alt+Left / Alt+Right † |
| Up | Alt+Up Arrow |
| Synchronize | Alt+Down Arrow |
| Toggle list ↔ property pane | F6 |
| Resize splitter | Tab to splitter, Up/Down |
| Copy property value / name+value | Ctrl+C / Ctrl+Shift+C |
| Refresh | F5 |
| Default action | Enter |
| Delete | Del |
| Focus search box | Ctrl+E † |

## 9. SQL it runs
- List queries: the OE-002 §9 folder queries supply the rows; one extra details query per folder
  selects only the visible optional columns and is matched to rows by object or principal ID
  (by name for databases and indexes). Examples: table row counts from `sys.partitions` (no
  VIEW DATABASE STATE needed), database sizes from `sys.master_files`, last backup from
  `msdb.dbo.backupset`. The database space columns (Data/Index Space Used, Space Available,
  Default File Group) visit each accessible online database and run only when one of them is
  visible. If the details query fails (for example for lack of permission), the cells stay
  empty.
- Property pane: the first time a single object row is selected in a folder, one details query
  reads every column of the folder type for all its rows (including the database space columns
  for Databases); the result is reused until the folder changes or is refreshed. Values the
  query cannot read stay empty.
- Search, per database in scope:
```sql
SELECT o.name, SCHEMA_NAME(o.schema_id) AS schema_name, o.type_desc, DB_NAME() AS database_name
FROM sys.all_objects AS o
WHERE o.name LIKE @pattern ESCAPE N'\'
ORDER BY o.name;
```
  The search also reads named, non-hypothetical indexes from `sys.indexes` in each database and
  includes the parent object in each index path. For server scope, `sys.databases` supplies the
  online databases visible to the login with `HAS_DBACCESS(name) = 1`.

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
- [ ] Ctrl+W closes the active Object Explorer Details tab when its list has focus (SH-007 §7 rule 5).

## 12. Dependencies
OE-001, OE-002, OE-003, OE-004, OE-005, OE-006, DLG-011, SH-006.

## 13. Sources
- Reference captures (version 22.12, 2026-11-19): `docs/reference-captures/context-menus.md` C-OED-HEADER; `dialogs.md` W-OED.
- https://learn.microsoft.com/ssms/object/object-explorer-details-pane
- https://learn.microsoft.com/ssms/scripting/generate-scripts-sql-server-management-studio (multi-object scripting from details)
- https://learn.microsoft.com/ssms/tutorials/ssms-configuration (screenshot `objectexplorerdetails.png`)
- https://learn.microsoft.com/ssms/sql-server-management-studio-keyboard-shortcuts (F7, F6, splitter keys)
