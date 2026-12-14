# QE-005 Editor connection and database selector

## 1. ID & name
`QE-005` Editor connection and database selector

## 2. Purpose
Each query editor owns exactly one connection. This spec covers connecting, disconnecting,
changing the connection, the Available Databases selector, and "Open Server in Object Explorer".

## 3. Phase / Priority
Phase 1. Priority: must.

## 4. Layout
Entry points only: SQL Editor toolbar controls 1–3 (SH-004), Query ▸ Connection ▸, the editor
context menu ▸ Connection ▸ (four items, shown in the reference screenshot), status bar (QE-007).

```
Connection ▸  Connect...
              Disconnect
              Disconnect All Queries
              Change Connection...
```

## 5. Controls

| Control | Type | Label | Enabled when | Behavior |
| --- | --- | --- | --- | --- |
| Connect | menu item / toolbar button | `Connect...` | editor disconnected | DLG-001 → attach. |
| Disconnect | menu item | `Disconnect` | editor connected and idle | Closes this editor's connection. |
| Disconnect All Queries | menu item | `Disconnect All Queries` | any editor connected or holding a lost connection (QE-003 §7) | Closes the connections of all query editors (not Object Explorer). Executing editors are skipped †. |
| Change Connection | menu item / toolbar button | `Change Connection...` | editor idle | DLG-001 → replace. |
| Available Databases | editable combo box in toolbar | — | connected and idle | Section 7. |
| Open Server in Object Explorer | menu item | `Open Server in Object Explorer` (Alt+F8) | connected | Section 7. |

## 6. Menus & context menus
As above.

## 7. Behavior

### Connection ownership
1. One connection per editor, opened when the editor is created (or on Connect) and closed with
   the tab. It is never shared with Object Explorer or other editors; IntelliSense uses its own
   (QE-004).
2. An editor created from Object Explorer or from another editor copies that source's connection
   parameters (including custom color and additional parameters) and opens a **new** physical
   connection, so no dialog is shown. The initial database is the OE node's database or the
   source editor's current database.
3. Session options from QE-008 are applied right after login.

### Connect / Change Connection
1. Both open DLG-001 pre-filled with the editor's current (or last) parameters.
2. Change Connection success: the old connection is closed (open transactions roll back — if
   `@@TRANCOUNT > 0`, first ask "There are uncommitted transactions… commit them?" as in QE-001),
   the new one attached; title, status bar, database list, color and IntelliSense cache update.
   The text and the displayed results stay.
3. Cancel or failure leaves the editor as it was.

### Disconnect
Closes the connection without prompts except the uncommitted-transaction prompt. Title becomes
`<file> - not connected`, status bar shows `Disconnected.`, database list empties. The next
Execute opens DLG-001.

### Available Databases
1. Shows the session's current database. Focusing the input or opening the drop-down fetches the
   accessible, online databases, sorted by name, including system databases. The list is cached
   for 30 s †.
   Version 22.4 of the reference lists all databases available to the login.
   While the list is being fetched, a thin indeterminate progress bar runs along the selector's
   bottom edge (accent color, left to right) so a short list is not mistaken for the full one †.
   It hides when the fetch succeeds or fails, and does not appear when the cached list is fresh.
2. Selecting a name runs `USE [name]` on the editor connection. Success: selector, tab title,
   status bar update; IntelliSense loads that database. Failure (no access, offline): error box
   with the server message; selector reverts.
3. The selector also follows changes made by executed scripts (`USE`), via the protocol's
   database-change notification.
4. Disabled while executing.
5. When connected to a single-database endpoint that forbids `USE` (some cloud databases),
   selecting another name reconnects with that database as initial catalog †.
6. Clicking the editable text area or pressing Ctrl+U in the editor focuses the input and
   selects the current name. Typing shows the first case-insensitive prefix match from the
   sorted list, with the suggested suffix selected so the next character replaces it.
   Backspace edits the typed prefix. An unmatched prefix stays editable. Enter applies the
   match, if any, and returns focus to the editor. Esc restores the current database and
   returns focus to the editor. Leaving the input without committing restores the current
   database. The drop-down button, Alt+Down and F4 open the full list. Picking a list item
   applies it immediately.

### Open Server in Object Explorer (Alt+F8)
If Object Explorer has no node for the editor's server+login, connect one (no dialog, same
parameters; password prompt only if not available). Then expand Databases and select the
editor's current database node; focus moves to Object Explorer.
- The new Object Explorer node reuses the editor's in-memory credentials, so no dialog appears.
  DLG-001 opens pre-filled with the editor's parameters only when they cannot be reused.
- System databases and snapshots are found under System Databases and Database Snapshots. Only
  the group that holds the database is expanded †.
- If an already loaded tree lacks the database (created later), Databases is refreshed once.
  If it is still missing, the Databases folder is selected †.

### Connection loss
Detected on the next round trip. Status `Disconnected.`; QE-003 describes reconnect on Execute.

### Many editors
No fixed limit on editors/connections. Each new connection appears as a separate session on the
server; the SPID in the title identifies it.

## 8. Keyboard shortcuts
Alt+F8 Open Server in Object Explorer · Ctrl+U focus the database input ·
Alt+Down or F4 open its drop-down when focused · Ctrl+N new editor on the same connection parameters.

## 9. SQL it runs
```sql
-- list
SELECT name FROM sys.databases WHERE HAS_DBACCESS(name) = 1 AND state = 0 ORDER BY name;
-- switch
USE [<name>];
-- transaction check before disconnect/change
SELECT @@TRANCOUNT;
```

## 10. Linux adaptation
Kerberos-authenticated editors rely on the ticket cache at each (re)connect; an expired ticket
produces the `kinit` guidance of DLG-001 §10.

## 11. Acceptance criteria
- [ ] The Connection submenu lists Connect..., Disconnect, Disconnect All Queries, Change Connection... in that order.
- [ ] A new editor opened from a database node in Object Explorer is connected with that database selected and a SPID different from every other editor.
- [ ] Choosing another database in the selector changes the session database; `SELECT DB_NAME()` confirms it, and the tab title and status bar show it.
- [ ] Executing `USE msdb` updates the selector to msdb.
- [ ] Selecting an inaccessible database shows the server error and the selector reverts.
- [ ] While the database list is being fetched, a loading bar runs along the selector's bottom edge; it hides on success or failure.
- [ ] Disconnect changes the title to `… - not connected` and empties the selector; Execute then opens the Connect dialog.
- [ ] Change Connection to another server keeps the editor text and updates title, status bar and color.
- [ ] Disconnect All Queries disconnects every idle query editor and leaves Object Explorer connected.
- [ ] Alt+F8 selects the editor's database node in Object Explorer, connecting the server there if needed.
- [ ] Disconnecting with an open transaction prompts before closing.

## 12. Dependencies
DLG-001, QE-001, QE-003, QE-007, QE-008, OE-001, SH-004.

## 13. Sources
- https://learn.microsoft.com/ssms/f1-help/database-engine-query-editor-sql-server-management-studio (Connect, Change connection, Available databases, Connection submenu, Open server in Object Explorer)
- https://learn.microsoft.com/ssms/quickstarts/ssms-connect-query-sql-server (change connection and change database screenshots)
- https://learn.microsoft.com/ssms/object/manage-objects-by-using-object-explorer (New Query from server/database)
- https://learn.microsoft.com/ssms/understand-sql-server-management-studio-windows-management (cached identity per connection)
- https://learn.microsoft.com/ssms/release-notes-22 (database dropdown lists all databases)
