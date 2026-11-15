# P2-003 Template Browser

## 1. ID & name
`P2-003` Template Browser and template parameters

## 2. Purpose
A tool window with a library of T-SQL templates that open in a query editor, plus the dialog
that fills `<name, type, default>` placeholders.

## 3. Phase / Priority
Phase 2. Priority: should.

## 4. Layout
Tool window `Template Browser` (the View menu item is "Template Explorer"; the source uses both
names), docked right by default.

```
| Template Browser                ▾ 📌 X |
| ⊟ 📁 SQL Templates                      |
|   ⊞ 📁 Backup                           |
|   ⊟ 📁 Database                         |
|       🗎 Attach Database                |
|       🗎 Create Database                |
|   ⊞ 📁 Index   ⊞ 📁 Stored Procedure ...|
|-----------------------------------------|
| Recently Used Templates                 |
|   🗎 Create Database                    |
```
The reference shows server-type buttons on top (engine, analysis, compact); TSDM has only the
engine tree. The lower list shows recently used templates (documented).

**Specify Values for Template Parameters** dialog (documented: grid with three columns;
Parameter and Type read-only):
```
+-- Specify Values for Template Parameters ------------------ [X] +
| +------------------+----------+------------------------------+ |
| | Parameter        | Type     | Value                        | |
| | Database_Name    | sysname  | Database_Name                | |
| +------------------+----------+------------------------------+ |
|                                    [ OK ] [ Cancel ] [ Help ]  |
+----------------------------------------------------------------+
```

## 5. Controls
| Control | Behavior |
| --- | --- |
| Template tree | Folders and `.sql` templates. Double-click or Enter opens (documented). Drag a template into an open editor to insert its text at the drop point †. |
| Recently used list | Last 10 opened templates; double-click opens. |
| Parameter grid | One row per distinct placeholder, in order of first appearance. Value pre-filled with the placeholder's default. |

## 6. Menus & context menus
- Template: `Open` · `Edit` · `---` · `Cut` · `Copy` · `Delete` · `Rename`.
- Folder: `New ▸ Folder`, `New ▸ Template` (documented) · `Paste` · `Delete` · `Rename` ·
  `Search...` †.

## 7. Behavior
1. **Open** creates a new query editor (asks for a connection like New Query) containing a
   *copy* of the template text; the tab is an unsaved `SQLQuery<n>.sql`.
2. **Edit** opens the template file itself; Ctrl+S saves the template (documented).
3. **New ▸ Template** creates an empty template in the folder with an editable name, then Edit
   to add text.
4. **Ctrl+Shift+M** (Query ▸ Specify Values for Template Parameters…, toolbar button) scans the
   active editor for `<parameter_name, data_type, default_value>` tokens (documented format),
   shows the dialog, and on OK replaces every occurrence of each token with its value. No
   tokens → message "No template parameters found." † Cancel changes nothing. One undo step.
5. Templates shipped with TSDM are original files covering the common folders (Backup,
   Database, Function, Index, Login, Role, Schema, Stored Procedure, Synonym, Table, Trigger,
   User, View, …). They are read-only resources copied to the user's template folder on first
   edit.
6. The tab context menu ▸ Open Containing Folder shows where a template lives (documented).

## 8. Keyboard shortcuts
Ctrl+Alt+T show window · Enter open · F2 rename · Del delete · Ctrl+Shift+M parameters dialog.

## 9. SQL it runs
None.

## 10. Linux adaptation
User templates live in `$XDG_DATA_HOME/tsdm/templates/sql/` (default
`~/.local/share/tsdm/templates/sql/`); shipped ones under the application's data directory.

## 11. Acceptance criteria
- [ ] Ctrl+Alt+T shows the Template Browser with a folder tree and a recently used list.
- [ ] Double-clicking Create Database opens a new editor with the template text and adds it to the recent list.
- [ ] Ctrl+Shift+M lists each placeholder once with its type and default; OK replaces all occurrences.
- [ ] Edit followed by Ctrl+S changes the template; reopening shows the change.
- [ ] New ▸ Folder and New ▸ Template create items that persist across restarts.
- [ ] Opening a template never modifies the template file.

## 12. Dependencies
QE-001, SH-006, SH-004.

## 13. Sources
- https://learn.microsoft.com/ssms/template/template-explorer
- https://learn.microsoft.com/ssms/template/templates-ssms
- https://learn.microsoft.com/ssms/template/open-a-template
- https://learn.microsoft.com/ssms/template/replace-template-parameters
