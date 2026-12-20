# P2-004 Registered Servers

## 1. ID & name
`P2-004` Registered Servers

## 2. Purpose
A tool window that stores named server connections in groups for one-click connect, new query
and export/import of the list.

## 3. Phase / Priority
Phase 2. Priority: should (local groups); could (multi-server queries). Central Management
Servers are out of scope.

## 4. Layout
Tool window `Registered Servers`, tabbed with Object Explorer.

```
| Registered Servers             ▾ 📌 X |
| ⊟ 🖥 Database Engine                   |
|   ⊟ 📁 Local Server Groups             |
|     ⊟ 📁 Production                    |
|         🖥 Accounts Payable            |
|         🖥 srv02,1444                  |
|     🖥 dev-local                       |
```

**New Server Registration** dialog = DLG-001 with a different footer and an extra group at the
bottom of the Login tab (documented fields):
```
| Registered server                                             |
|   Registered server name:        [Accounts Payable        ]   |
|   Registered server description: [                         ]  |
|                              [ Test ] [ Save ] [ Cancel ] [ Help ] |
```
Tabs: General (= Login), Connection Properties, Always Encrypted, Additional Connection
Parameters. `Test` and `Save` replace `Connect` and `Options` (documented).

**New Server Group Properties**: `Group name:`, `Group description:`, OK/Cancel.

## 5. Controls
| Control | Behavior |
| --- | --- |
| Tree | Root `Local Server Groups`; groups nest; servers are leaves showing the registered name (tooltip: real server name + description). |
| Registered server name | Defaults to the Server name; can be a friendly name (documented). Unique among the servers of its group, and group names among sibling groups (case-insensitive) †. |
| Test | Attempts the connection and reports "Connection test was successful." † or the error. |
| Save | Stores the registration (password only if Remember password; keyring). |

## 6. Menus & context menus
- Server: `New Query` · `Object Explorer` (connects OE) · `---` · `Tasks ▸` Move To..., Import...,
  Export... · `---` · `Delete` · `Rename` † · `Properties...` (edit registration).
- Group: `New Server Registration...` · `New Server Group...` · `New Query` (could; multi-server)
  · `Object Explorer` (connects all) † · `Tasks ▸` Move To..., Import..., Export... · `Delete` ·
  `Properties...`.
- Object Explorer server node ▸ `Register...` opens the registration dialog pre-filled
  (documented) with the connected server's settings and its server name as the registered name;
  the password is never copied and the server is saved under `Local Server Groups` †.

## 7. Behavior
1. Double-click a server = New Query †; Enter = Object Explorer.
2. Custom status bar color from the registration applies to editors opened from it
   (QE-007; documented).
3. Delete asks for confirmation; deleting a group deletes its content.
4. Move To... shows the group tree to pick a destination; drag and drop also moves.
5. **Export...**: choose a group or server (the item the menu was opened on is preselected), a
   file (`.regsrvr`-style XML in the reference; TSDM writes JSON only †, `.json` added when the
   name has no extension), and whether to include user names and passwords (documented check box
   "Do not include user names and passwords in the export file", checked by default). TSDM never
   exports passwords, so the check box only decides the user names †; password-like keys are also
   removed from Additional Connection Parameters. Exporting `Local Server Groups` exports its
   content; another group exports itself with its content.
6. **Import...**: choose file and target group (Import on a server targets the server's group).
   Groups whose name already exists in the target are merged †; each server name conflict asks
   whether to overwrite, which replaces the existing registration's settings in place, and "No"
   skips that server †. Imported items get new ids. A file that is not a TSDM export, or one from a
   newer format version, is reported and nothing is imported.
7. **Multi-server query** (could): New Query on a group opens one editor that runs each batch on
   every server in the group and merges results with a leading `Server Name` column; the status
   bar turns pink † and shows the group name (documented feature "execute statements against
   multiple servers"). The editor's Query Options ▸ Results ▸ Multiserver choices (QE-008 §5)
   control the `Server Name` and `Login Name` columns and the merging.
   TSDM †: the group's servers and those of its subgroups are connected in tree order, each like
   New Query on one server: remembered password, or DLG-001 when one is missing. A server whose
   connection is canceled is left out, and nothing opens when none connects. The editor's server is
   the group name and its status bar color is `#F4B6C2`. Each batch runs on the servers one after
   another; the combined result sets appear once every server finished the batch. Messages are
   prefixed `<registered name>: `. A server that fails reports its error and the others still run.
   The run fails if any server fails. Change Database applies to every server, and the database
   list is the first server's.
8. Storage: `$XDG_CONFIG_HOME/tsdm/registered-servers.json`.

## 8. Keyboard shortcuts
Ctrl+Alt+G show window · F2 rename · Del delete · Enter connect.

## 9. SQL it runs
None of its own (Test runs the DLG-001 facts batch).

## 10. Linux adaptation
- No automatic registration of local instances and no service-state icons (both rely on Windows
  service discovery).
- Passwords in the keyring only; export never contains them.

## 11. Acceptance criteria
- [ ] Ctrl+Alt+G shows the Registered Servers window with `Local Server Groups`.
- [ ] New Server Registration saves a server under a friendly name; Test reports success or the error.
- [ ] New Query on a registered server opens a connected editor without showing the Connect dialog (when the password is remembered).
- [ ] Groups can be created, nested, renamed and deleted; servers can be moved between groups.
- [ ] Export then Import on another profile recreates groups and servers without passwords.
- [ ] Register... on an Object Explorer server pre-fills the dialog.
- [ ] A registered custom color appears in the editor status bar.

## 12. Dependencies
DLG-001, QE-005, QE-007, OE-001, SH-006.

## 13. Sources
- https://learn.microsoft.com/ssms/register-servers/register-servers
- https://learn.microsoft.com/ssms/register-servers/registered-servers-f1-help
- https://learn.microsoft.com/ssms/register-servers/create-a-new-registered-server-sql-server-management-studio
- https://learn.microsoft.com/ssms/register-servers/create-or-edit-a-server-group-sql-server-management-studio
- https://learn.microsoft.com/ssms/register-servers/export-registered-server-information-sql-server-management-studio
- https://learn.microsoft.com/ssms/register-servers/import-registered-server-information-sql-server-management-studio
- https://learn.microsoft.com/ssms/register-servers/execute-statements-against-multiple-servers-simultaneously
- https://learn.microsoft.com/ssms/register-servers/register-a-connected-server-sql-server-management-studio
