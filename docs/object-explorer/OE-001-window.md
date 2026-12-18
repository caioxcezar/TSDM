# OE-001 Object Explorer window and toolbar

## 1. ID & name
`OE-001` Object Explorer window and toolbar

## 2. Purpose
The tool window that holds the server tree. Defines the window frame, its toolbar, connect and
disconnect, lazy loading, refresh and stop. The tree's content is in OE-002, icons in OE-003,
menus in OE-004.

## 3. Phase / Priority
Phase 1. Priority: must.

## 4. Layout
Tool window, docked left, 300 px wide by default, visible by default.

```
+----------------------------------------+
| Object Explorer                 ▾ 📌 X |
+----------------------------------------+
| Connect▾  🔌  🔌✖  ■  ▽  ⟳  ⊞  ∿      |  toolbar
+----------------------------------------+
| ⊟ 🖥 srv01 (SQL Server 16.0.4135 - sa) |
|   ⊟ 📁 Databases                       |
|     ⊞ 📁 System Databases              |
|     ⊞ 📁 Database Snapshots            |
|     ⊞ 🛢 Sales                         |
|   ⊞ 📁 Security                        |
|   ⊞ 📁 Server Objects                  |
|   ⊞ 📁 Management                      |
|   ⊞ ⏱ SQL Server Agent                 |
|   ⊞ 📁 XEvent Profiler                 |
| ⊞ 🖥 srv02,1444 (SQL Server 15.0 - app)|
+----------------------------------------+
```

Toolbar order follows the version 22 screenshot `research/screenshots/object-explorer.png`:
Connect drop-down, connect (plug), disconnect (plug with red x), stop (square), filter (funnel),
refresh (circular arrow), group by schema (tree icon; added in 22.4 "between the Refresh and Show
Policy Health icons"), activity monitor (pulse line).

## 5. Controls

| # | Control | Type | Label / tooltip | Default | Enabled when | Behavior |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | Connect | drop-down button with text | `Connect ▾` | — | always | Menu with one entry `Database Engine...` (the reference lists Database Engine..., Analysis Services..., Integration Services..., Reporting Services..., Azure Storage..., Azure-SSIS Integration Runtime..., each with an icon; C-OE-CONNECTMENU). Opens DLG-001. |
| 2 | Connect Object Explorer | button | `Connect Object Explorer` | — | always | Opens DLG-001 directly. |
| 3 | Disconnect | button | `Disconnect` | disabled | a node is selected | Disconnects the server that owns the selected node. |
| 4 | Stop | button | `Stop` | disabled | a tree load is in progress | Cancels the running population query (documented). Drawn red while enabled (TB-OE). |
| 5 | Filter | button | `Filter` | disabled | selected folder supports filtering | Opens Filter Settings (OE-005). Shows a highlighted state when the selected folder has an active filter †. |
| 6 | Refresh | button | `Refresh (F5)` | disabled | a node is selected | Reloads the selected node's children (F5). |
| 7 | Group by Schema | toggle | `Group by schema` (tooltip, lower-case s) | off (default set in DLG-010 ▸ Object Explorer ▸ General) | a server is connected | Toggle button; OE-002 §7.5. Placed after Refresh; Activity Monitor follows once P2-002 lands. `should`. |
| 8 | Activity Monitor | button | `Activity Monitor` | hidden until P2-002 | server node context | Opens Activity Monitor for the selected node's server. |
| 9 | Tree | tree view, single selection | — | empty | — | OE-002. |

## 6. Menus & context menus
- Node context menus: OE-004.
- Right-click on empty tree area: no menu.
- Connect drop-down: `Database Engine...`.

## 7. Behavior

Stop invalidates outstanding loads for the affected node. Refresh supersedes the previous load. Discard late children, errors and status from either load. A node with no completed load keeps its expand arrow until a current request finishes, including after Stop or a failed first attempt.

### Connect
1. DLG-001 success adds a root node at the bottom of the tree, selects it and expands it one
   level.
2. Root node text: `<server name> (SQL Server <version> - <login>)`, e.g.
   `srv01 (SQL Server 16.0.4135 - sa)`. `<server name>` is the text typed in the dialog.
3. Multiple servers can be connected at once (documented).
4. Tree queries, dialogs and designers for a server draw from a connection pool built from the
   server node's parameters; idle pooled connections close after 4–8 minutes or immediately via
   Help ▸ Close Idle SQL Connections (documented connection-pooling behavior). Query editors
   always use their own non-pooled connection (QE-005).

### Lazy loading
1. A folder's children are queried the first time it is expanded (documented). While loading,
   the folder's own text gains the suffix ` (expanding...)` (for example `Tables (expanding...)`, C-TABLES) and Stop is enabled; no placeholder child is added.
2. The UI stays responsive; other nodes can be selected and expanded during a load.
3. Stop cancels the query; the folder shows what was loaded so far. Later actions such as
   filtering act only on that partial list until the folder is refreshed (documented).
4. Children are not reloaded automatically; the user refreshes (documented). Exceptions †:
   after TSDM itself creates, renames or deletes an object through a dialog or tree command, the
   affected parent folder refreshes automatically (version 22.6 does this for new objects).
5. Limit: the reference tree stops displaying beyond 65,536 nodes. TSDM uses a virtualized tree
   with no fixed limit, but when one folder returns more than 65,536 children it shows the first
   65,536 and a last node `(more items not shown; apply a filter)` †.

### Refresh
1. Refresh on a folder re-runs its query and rebuilds its children. Expanded descendants that
   still exist are re-expanded; the selection is kept if the node still exists, else the
   refreshed node is selected.
2. Refresh on an object node reloads that node's child folders.
3. Refresh on the server node re-reads server facts and collapses nothing.

### Disconnect
1. Removes the root node and closes its metadata connection. Query editors opened from that
   server keep their own connections.
2. No confirmation.
3. If the connection drops on its own, the next tree query fails with an error box
   ("Failed to retrieve data for this request." plus provider details); the root icon gets a
   disconnected overlay; Refresh on the root reconnects using stored parameters (prompting for
   the password when it was not remembered) †.

### Default action (double-click or Enter)
- Folder or expandable node: expand/collapse.
- Leaf object nodes: the action marked *default* in OE-004 (for example stored procedure →
  Modify; login → Properties). The source says double-click performs "the most common task".

### Selection and focus
- Single selection only (documented). Multi-select is done in OED (OE-008).
- Selecting a node updates: toolbar enabled states, the Properties window is *not* affected,
  OED content if OED is open and synchronized.
- Typing letters jumps to the next visible node whose text starts with them (type-ahead, 1 s
  reset).

### Drag and drop
Dragging an object node into a query editor inserts its name at the drop position. Options
(DLG-010 ▸ Object Explorer ▸ Commands): prefix with schema (default true); surround with brackets
(default true). Names containing spaces or `]` are always bracketed. Dragging a **Columns**
folder inserts all column names separated by `, ` †.

### Hide system objects
Option "Hide system objects in Object Explorer" (DLG-010 ▸ Object Explorer ▸ General) removes System
Databases and the System Tables / System Views / System Stored Procedures folders. It applies to
servers connected after the change; the reference requires a restart, TSDM applies it on the
next connect or root refresh.

### Output logging
With **Tools ▸ Options ▸ Output Window ▸ Object Explorer** enabled (the default), every tree
query writes its node path, SQL batch text, UTC begin and end timestamps, and elapsed time to
the **Object Explorer** channel in **View ▸ Output**. The setting applies without restarting.
The trace includes the initial server facts query and root refresh. Parameterized SQL retains its
placeholders. The final entry records cancellation or failure when the query does not complete.

## 8. Keyboard shortcuts
F8 focus window; F5 refresh; Del delete; F2 rename; Enter default action; Right/Left
expand/collapse; numeric `*` expand all below; Shift+F10 / Menu context menu; F7 open details.

## 9. SQL it runs
On connect: the session facts batch in DLG-001 §9. Per-folder queries: OE-002 §9.

## 10. Linux adaptation
- No service state badge on the server icon (the reference reads it through WMI). The icon
  shows only connected/disconnected.
- "Start PowerShell", service Start/Stop/Restart and "Register" via Windows facilities are not
  offered.

## 11. Acceptance criteria
- [ ] Stop the first expansion before any row arrives. Deliver the old rows and completion. The node stays expandable, Stop stays idle, and expanding it again starts a fresh load.
- [ ] The toolbar shows Connect▾, Connect, Disconnect, Stop, Filter, Refresh in that order.
- [ ] After connecting, a root node appears with text `<server> (SQL Server <version> - <login>)` and is expanded one level.
- [ ] A second connection adds a second root node; both stay usable.
- [ ] Expanding Databases the first time runs one query and appends ` (expanding...)` to its label until it returns, with no placeholder child.
- [ ] Stop during a long expansion cancels it and leaves a partial list.
- [ ] Creating a table in a query editor does not change the tree until Refresh is used on Tables.
- [ ] F5 on a folder reloads it and keeps expanded children expanded.
- [ ] Disconnect removes the root node without confirmation and leaves open query editors connected.
- [ ] Only one node can be selected at a time.
- [ ] Dragging `dbo.Customers` into an editor inserts `[dbo].[Customers]` with default options.
- [ ] With "Hide system objects" on, a newly connected server shows no System Databases folder.

## 12. Dependencies
SH-006, DLG-001, OE-002, OE-003, OE-004, OE-005.

## 13. Sources
- Reference captures (version 22.12): `docs/reference-captures/context-menus.md` TB-OE (toolbar tooltips), C-OE-CONNECTMENU, C-OE-TITLEMENU, C-TABLES (expanding suffix).
- https://learn.microsoft.com/ssms/object/object-explorer
- https://learn.microsoft.com/ssms/object/manage-objects-by-using-object-explorer
- https://learn.microsoft.com/ssms/object/open-and-configure-object-explorer
- https://learn.microsoft.com/ssms/object/connect-to-an-instance-from-object-explorer (screenshot `connect-db-engine.png`)
- https://learn.microsoft.com/ssms/object/hide-system-objects-in-object-explorer
- https://learn.microsoft.com/ssms/menu-help/options-sql-server-object-explorer-commands
- https://learn.microsoft.com/ssms/menu-help/options-output-window-page
- https://learn.microsoft.com/ssms/release-notes-22
- https://learn.microsoft.com/ssms/connection-pooling-sql-server-management-studio
- Screenshots in `research/screenshots/`: `object-explorer.png`, `ssms.png`.
