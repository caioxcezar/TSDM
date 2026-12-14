# P2-005 Solutions and projects

## 1. ID & name
`P2-005` Solutions, script projects and Solution Explorer

## 2. Purpose
Groups query files and saved connection definitions into projects, and projects into a solution,
shown in a Solution Explorer tool window.

## 3. Phase / Priority
Phase 2. Priority: could.

## 4. Layout
Tool window `Solution Explorer` (Ctrl+Alt+L), docked right.

```
| Solution Explorer               ▾ 📌 X |
| [⌂] [⟳] [🗎 show all] [🔧 properties]   |
| ⊟ 🗂 Solution 'Billing' (1 project)     |
|   ⊟ 📦 BillingScripts                   |
|     ⊟ 📁 Connections                    |
|         🔌 srv01:sa                     |
|     ⊟ 📁 Queries                        |
|         🗎 monthly_close.sql            |
|         🗎 fix_rounding.sql             |
|     ⊟ 📁 Miscellaneous                  |
|         🗎 notes.txt                    |
```
The three project folders (Connections, Queries, Miscellaneous) are the reference's script
project structure.

**New Project** dialog: template list with one entry `SQL Scripts`; `Name:`, `Location:` +
`Browse...`, `Solution name:`, `[x] Create directory for solution`; OK/Cancel.

## 5. Controls
| Control | Behavior |
| --- | --- |
| Tree | Double-click a query opens it in an editor using its associated connection. F2 renames. Drag files between folders/projects to move; Ctrl+drag copies (documented move/copy). |
| Properties (F4) | Solution: name, path, description. Project: name, full path. File: name, full path. Connection: server, authentication, login, initial database, timeouts, created date (documented view/change of connection properties). |

## 6. Menus & context menus
- Solution: `Add ▸ New Project..., Existing Project...` · `Rename` · `Open Folder in File
  Manager` † · `Properties`.
- Project: `Add ▸ New Item... (Ctrl+Shift+A), Existing Item... (Shift+Alt+A)` · `Remove` ·
  `Rename` · `Properties`.
- Connections folder: `New Connection...` (DLG-001; saved without password).
- Connection: `New Query` · `Remove` · `Properties`.
- Query: `Open` · `Open With...` † · `Cut/Copy/Remove/Rename` · `Properties`.
- File menu: New ▸ Project..., Open ▸ Project/Solution..., Close Solution, Recent Projects and
  Solutions; Project menu items of SH-002.

## 7. Behavior
1. Creating a project creates a solution if none is open. One solution at a time. With
   Options ▸ Startup **Open most recent solution** checked, startup reloads the solution open at
   the previous exit and its `.sql` files (SH-001 §7 Startup).
2. New Item adds a `SQLQuery<n>.sql` under Queries and opens it; it is associated with the
   connection selected in the Add dialog (or prompts).
3. A query opened from the project connects with its associated connection (directly when the
   password is remembered or the authentication needs none; otherwise DLG-001 opens pre-filled
   to ask for it); Change Connection
   in the editor can update the association after confirmation (documented tasks: associate /
   change connection of a query).
4. Remove takes an item out of the project; Delete (Del) also deletes the file after
   confirmation. A file open in an editor is not renamed, moved or deleted; TSDM asks to close
   it first †. Moving or copying a query to another project keeps its connection association and
   copies the connection definition when the target project lacks it †. Rename keeps the
   extension when the new name has none.
5. Files that are open but not part of any project appear under a virtual `Miscellaneous Files`
   node when that option is on (documented concept).
6. Closing a solution prompts to save modified items.
7. **File formats.** The reference uses its own solution and project file types and says they
   cannot be opened by other IDEs. TSDM uses its own formats: `<name>.tsdmsln` (JSON: list of
   project paths) and `<name>.tsdmproj` (JSON: connections without secrets, queries with
   connection reference, miscellaneous files). Import of the reference formats is `could`.
   Both files are indented JSON with a `version` (currently `1`):
   - `.tsdmsln`: `{ "version": 1, "projects": ["Scripts/Scripts.tsdmproj"] }`
   - `.tsdmproj`: `{ "version": 1, "connections": [{ "name": "srv01:sa", "profile": { … }, "created": … }],
     "queries": [{ "path": "monthly_close.sql", "connection": "srv01:sa" }], "miscellaneous": ["notes.txt"] }`.
     `profile` holds the DLG-001 connection settings; any `Password`/`PWD` pair in additional
     parameters is dropped before saving.
   The New Project dialog proposes `SQL Scripts<n>`; "Create directory for solution" places
   both files under `Location/<solution name>/`, with each project in its own subfolder.
   Opening a `.tsdmproj` on its own creates an unsaved solution named after the project; closing
   it asks to save that solution.
8. **Projects location.** The reference has no "projects location" option. It remembers where a
   project was last opened or saved and starts there next time (documented task "Change the
   default location for projects"). TSDM does the same: creating a project through New Project,
   opening a solution or project, or saving a solution stores the folder that holds the
   solution's or project's own folder (`<Location>/Billing/Billing.tsdmsln` → `<Location>`), or
   the file's folder when the file doesn't sit in a folder named after it. New Project's
   `Location:`, the Open Project/Solution chooser and the Save Solution chooser start in the
   stored folder. When nothing is stored or the folder no longer exists, they use
   `~/Documents/TSDM/Projects`. The folder is kept in `settings.json`
   (`environment.projects.location`) so it survives a restart. Options doesn't show it; DLG-010
   leaves the reference's Projects and Solutions page out of scope.

## 8. Keyboard shortcuts
Ctrl+Alt+L show · Ctrl+Shift+N new project · Ctrl+Shift+O open solution · Ctrl+Shift+A /
Shift+Alt+A add new / existing item · F2 rename · Del delete.

## 9. SQL it runs
None.

## 10. Linux adaptation
Own file formats; paths inside project files are stored relative with `/` separators. Passwords
are never stored in project files.

## 11. Acceptance criteria
- [ ] File ▸ New ▸ Project creates a solution with one project containing Connections, Queries and Miscellaneous folders.
- [ ] Add ▸ New Item creates a query file in the project and opens it.
- [ ] Reopening the solution and double-clicking the query opens it connected to its associated server (password prompt if not remembered).
- [ ] Items can be renamed, removed, moved and copied between projects.
- [ ] Project files contain no passwords.
- [ ] Closing the solution prompts for unsaved items.
- [ ] New Project, Open Project/Solution and Save Solution start in the folder of the last created, opened or saved solution or project, falling back to `~/Documents/TSDM/Projects`.

## 12. Dependencies
SH-002, SH-006, SH-008, QE-001, QE-005, DLG-001.

## 13. Sources
- https://learn.microsoft.com/ssms/solution/solution-explorer
- https://learn.microsoft.com/ssms/solution/solutions-sql-server-management-studio
- https://learn.microsoft.com/ssms/solution/projects-sql-server-management-studio
- https://learn.microsoft.com/ssms/solution/files-that-manage-solutions-and-projects
- https://learn.microsoft.com/ssms/solution/create-a-project
- https://learn.microsoft.com/ssms/solution/associate-a-query-with-a-connection-in-a-project
- https://learn.microsoft.com/ssms/solution/miscellaneous-files
- https://learn.microsoft.com/ssms/solution/change-the-default-location-for-projects
