# SH-004 SQL Editor toolbar

## 1. ID & name
`SH-004` SQL Editor toolbar

## 2. Purpose
Toolbar for the active query editor: connection, database selector, execute/cancel/parse, plan and
statistics toggles, result destination, comment and indent commands.

## 3. Phase / Priority
Phase 1. Priority: must. Buttons bound to phase 2 features are present but disabled until then.

## 4. Layout
Second toolbar row. Shown automatically when a query editor becomes active; it can also be shown
manually from View ▸ Toolbars ▸ SQL Editor, in which case every control is disabled while no
query editor is open (documented).

Order taken from the reference screenshot of this toolbar and confirmed by the version 22
screenshots (`research/screenshots/ssms.png`, `help menu option.png`), which end the row with an
overflow button `…`:

```
⋮ [Connect][ChangeConn] | [master              ▾] | [▶ Execute][■][✓] [EstPlan][QryOpts][ISense] | [ActPlan][LiveStats][ClientStats] | [ToText][ToGrid][ToFile] | [Comment][Uncomment] | [Outdent][Indent] | [TemplParams] ▾
     1        2                    3                    4       5  6     7       8       9            10       11         12              13      14      15          16       17             18      19          20
```

## 5. Controls

| # | Control | Type | Tooltip / label | Default | Enabled when | Behavior |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | Connect | button (plug icon) | Connect | — | editor is disconnected | Opens DLG-001; on success attaches the connection to this editor. |
| 2 | Change Connection | button (plug with arrows) | Change Connection | — | editor exists and is not executing | Opens DLG-001; on success replaces the editor's connection (QE-005). |
| 3 | Available Databases | editable combo box, 240 px | Available Databases | current database | connected and not executing | Lists databases; choosing one switches the session database (QE-005). |
| 4 | Execute | button, icon (green triangle) + text `Execute` | Execute (F5) | — | not executing (a disconnected editor shows DLG-001 first) | QE-003. |
| 5 | Cancel Executing Query | button (square) | Cancel Executing Query (Alt+Break) | disabled | executing | QE-003. Red while enabled. |
| 6 | Parse | button (check mark) | Parse (Ctrl+F5) | — | connected and not executing | QE-003. |
| 7 | Display Estimated Execution Plan | button | Display Estimated Execution Plan (Ctrl+L) | — | connected, not executing, P2-001 | P2-001. |
| 8 | Query Options | button | Query Options | — | editor active | QE-008. |
| 9 | IntelliSense Enabled | toggle | IntelliSense Enabled (Ctrl+B, Ctrl+I) | on | editor active, not SQLCMD mode | QE-004. |
| 10 | Include Actual Execution Plan | toggle | Include Actual Execution Plan (Ctrl+M) | off | editor active, P2-001 | P2-001. |
| 11 | Include Live Query Statistics | toggle | Include Live Query Statistics | off | editor active, P2-001 | P2-001. |
| 12 | Include Client Statistics | toggle | Include Client Statistics (Shift+Alt+S) | off | editor active | QE-006. |
| 13 | Results to Text | radio toggle | Results to Text (Ctrl+T) | off | editor active, not executing | QE-006. |
| 14 | Results to Grid | radio toggle | Results to Grid (Ctrl+D) | on | same | QE-006. |
| 15 | Results to File | radio toggle | Results to File (Ctrl+Shift+F) | off | same | QE-006. |
| 16 | Comment out the selected lines | button | Comment out the selected lines. (Ctrl+K, Ctrl+C) | — | editor focused | QE-002. |
| 17 | Uncomment the selected lines | button | Uncomment the selected lines. (Ctrl+K, Ctrl+U) | — | editor focused | QE-002. |
| 18 | Decrease Indent | button | Decrease Indent | — | editor focused | QE-002. |
| 19 | Increase Indent | button | Increase Indent | — | editor focused | QE-002. |
| 20 | Specify Values for Template Parameters | button | Specify Values for Template Parameters (Ctrl+Shift+M) | — | editor active, P2-003 | P2-003. |

Version 22 moved "enable by default" settings for items 10–12 into Options (DLG-010, Query
Execution ▸ General); the toggle defaults above follow those settings.

## 6. Menus & context menus
- Right-click: toolbar visibility list.
- Overflow chevron as in SH-003.
- The Available Databases list shows database names sorted alphabetically (case-insensitive),
  system databases included, offline or inaccessible databases excluded. Version 22.4 lists all
  databases the login can see.

## 7. Behavior
1. All state is **per editor**. Switching tabs updates every control to the newly active editor's
   state (database, toggles, result destination, executing/idle).
2. While an editor is executing: Execute, Parse, Estimated Plan, the database list, the result
   destination radios and Change Connection are disabled; Cancel is enabled.
3. Changing the result destination affects the *next* execution, not results already shown.
4. If the editor loses its connection, Connect becomes enabled and the database list shows empty
   text and is disabled.
5. Toggle buttons show a pressed/outlined state when on (the screenshot shows IntelliSense and
   Results to Grid outlined).
6. When a non-query document is active (designer, OED), the toolbar stays visible if it was
   visible, with all controls disabled.

## 8. Keyboard shortcuts
F5 (Execute), Alt+Break (Cancel), Ctrl+F5 (Parse), Ctrl+L, Ctrl+M, Shift+Alt+S,
Ctrl+T, Ctrl+D, Ctrl+Shift+F, Ctrl+K Ctrl+C, Ctrl+K Ctrl+U, Ctrl+B Ctrl+I, Ctrl+Shift+M.
Ctrl+U focuses the database input from the query editor. Alt+Down or F4 opens its list when
the selector has focus (QE-005).

## 9. SQL it runs
Populating the database list (QE-005):

```sql
SELECT name FROM sys.databases
WHERE HAS_DBACCESS(name) = 1 AND state = 0
ORDER BY name;   -- engine 14.0 (2017) or later is the minimum supported
```

Selecting an entry runs `USE [<name>];` on the editor's connection.

## 10. Linux adaptation
`Alt+Break` has an additional default binding (SH-007) because many laptop keyboards have no
Pause/Break key.

## 11. Acceptance criteria
- [ ] The toolbar appears when a query editor is activated and lists the 20 controls in the documented order.
- [ ] With the toolbar shown manually and no editor open, all controls are disabled.
- [ ] The database list shows the editor's current database and updates after `USE otherdb` is executed in the editor.
- [ ] During execution, Cancel is the only enabled execution control.
- [ ] Exactly one of Results to Text/Grid/File is active, default Grid.
- [ ] Switching between two editors with different databases and destinations updates the toolbar immediately.
- [ ] Comment and Uncomment add/remove `--` at the start of each selected line.
- [ ] Tooltips show the shortcuts listed in the table.

## 12. Dependencies
SH-001, QE-001, QE-002, QE-003, QE-004, QE-005, QE-006, QE-008, DLG-001.

## 13. Sources
- https://learn.microsoft.com/ssms/f1-help/database-engine-query-editor-sql-server-management-studio (toolbar button list and screenshot `editor-toolbar.png`)
- https://learn.microsoft.com/ssms/tutorials/ssms-tricks (comment/indent buttons)
- https://learn.microsoft.com/ssms/sql-server-management-studio-keyboard-shortcuts
- https://learn.microsoft.com/ssms/release-notes-22
- Screenshots in `research/screenshots/`: `ssms.png`, `help menu option.png`.
