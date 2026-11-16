# SH-003 Standard toolbar

## 1. ID & name
`SH-003` Standard toolbar

## 2. Purpose
Always-available toolbar with navigation, file, New Query, undo/redo and window shortcuts.

## 3. Phase / Priority
Phase 1. Priority: must.

## 4. Layout
First toolbar row, left-aligned, 28 px high, 16×16 icons, icon-only except **New Query**, which
shows icon and text. A drag grip is at the left end; an overflow button `…` at the right end
holds the buttons that do not fit (version 22 shows it permanently).

Version 22 order, from the screenshots `research/screenshots/ssms.png`, `help menu option.png`,
`git menu option.png` and `unified-settings.gif`:

```
⋮ [◀▾][▶] | [New▾][Save][SaveAll] | [🗎 New Query][DB Query] | [Undo▾][Redo▾] | [ActMon][Folder] | … 
   1   2      3     4      5          6               7            8     9        10      11      12
```

Differences from version 21 (documented in older screenshots): the Cut/Copy/Paste buttons and the
Find combo box are gone (search moved to the title-bar feature search, SH-001); the Open File
button is gone (File ▸ Open, Ctrl+O). The reference's buttons for other server types (multi-
dimensional, DAX) are not carried over.

## 5. Controls

| # | Control | Type | Tooltip / label | Default | Enabled when | Behavior |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | Navigate Backward | split button | Navigate Backward (Ctrl+-) | disabled | navigation history has a previous entry | Click: go back. Arrow: list of recent locations. |
| 2 | Navigate Forward | button | Navigate Forward (Ctrl+Shift+-) | disabled | history has a next entry | Go forward. |
| 3 | New | split button | New File (Ctrl+Alt+N) | enabled | always | Click: File ▸ New ▸ File. Arrow: the File ▸ New submenu. |
| 4 | Save | button | Save `<name>` (Ctrl+S) | disabled | active document savable | File ▸ Save. |
| 5 | Save All | button | Save All (Ctrl+Shift+S) | disabled | any document open | File ▸ Save All. |
| 6 | New Query | button with text | `New Query` — tooltip New Query (Ctrl+N) | enabled | always | Opens a query editor of the type of the current connection, with the same authentication (documented). Connection used, in order: active editor's connection; server of the node selected in Object Explorer (database context from the node, or the login's default database for a server node); otherwise DLG-001. |
| 7 | Database Engine Query | button | Database Engine Query | enabled | always | Opens a new query editor and DLG-001 for its connection (documented button; File ▸ New ▸ Database Engine Query). |
| 8 | Undo | split button | Undo (Ctrl+Z) | disabled | undo history | Arrow lists undo steps; choosing step *n* undoes *n* steps. |
| 9 | Redo | split button | Redo (Ctrl+Shift+Z) | disabled | redo history | Same for redo. |
| 10 | Activity Monitor | button | Activity Monitor (Ctrl+Alt+A) | enabled | P2-002 implemented | Opens Activity Monitor for the OE-selected server; if none, DLG-001. Hidden in phase 1. |
| 11 | Open folder † | button | Open Containing Folder † | disabled | active document is a saved file | Opens the folder of the active file in the file manager. `UNSPECIFIED (OQ-003)`: the screenshots show a folder-with-magnifier icon here but no tooltip. |
| 12 | Overflow | menu button `…` | — | — | always | Lists hidden buttons and an `Add or Remove Buttons ▸` check list for this toolbar's buttons †. |

## 6. Menus & context menus
- Right-click on the toolbar: toolbar visibility list (SH-001 §6).
- Overflow `…`: buttons that do not fit, in order, as a vertical menu.

## 7. Behavior
1. Enabled state is re-evaluated when focus changes, the active document changes, a selection
   changes, or the clipboard changes.
2. Tooltips appear after 500 ms hover and include the shortcut in parentheses.
3. The toolbar can be dragged by its grip to another row or position within the toolbar area;
   position persists. Floating toolbars are not supported.
4. New Query from a database node opens the editor with that database selected; from a server
   node, with the login's default database (documented).
5. If New Query needs a connection and DLG-001 is canceled, no editor is opened.
6. The new editor inherits the status bar color of the server node it came from (QE-007).

## 8. Keyboard shortcuts
Ctrl+N, Ctrl+Alt+N, Ctrl+S, Ctrl+Shift+S, Ctrl+Z, Ctrl+Shift+Z, Ctrl+-, Ctrl+Shift+-,
Ctrl+Alt+A.

## 9. SQL it runs
None directly.

## 10. Linux adaptation
Open Containing Folder uses the desktop's file manager through the freedesktop file-manager
interface (falls back to `xdg-open <folder>`).

## 11. Acceptance criteria
- [ ] The toolbar shows the controls in the order of the table, with separators between the groups shown in the wireframe.
- [ ] New Query is the only button with a text label.
- [ ] There are no Cut, Copy, Paste or Find controls on this toolbar.
- [ ] With no document open, Save, Save All, Undo and Redo are disabled.
- [ ] Clicking New Query with a server selected in Object Explorer opens a connected editor in the login's default database without showing the Connect dialog.
- [ ] Clicking New Query with a database node selected opens the editor with that database in the database selector.
- [ ] Clicking New Query with nothing connected opens the Connect dialog; Cancel opens no editor.
- [ ] Database Engine Query always shows the Connect dialog.
- [ ] Narrowing the window moves trailing buttons into the overflow menu instead of clipping them.

## 12. Dependencies
SH-001, SH-002, QE-001, QE-005, OE-001.

## 13. Sources
- https://learn.microsoft.com/ssms/scripting/open-an-editor-sql-server-management-studio (New Query and Database Engine Query buttons)
- https://learn.microsoft.com/ssms/object/manage-objects-by-using-object-explorer (New Query from server or database)
- https://learn.microsoft.com/ssms/sql-server-management-studio-keyboard-shortcuts (live version 22 page)
- https://learn.microsoft.com/ssms/tutorials/ssms-configuration (version 21 toolbar screenshot, for the differences)
- Screenshots in `research/screenshots/`: `ssms.png`, `help menu option.png`, `git menu option.png`, `unified-settings.gif`.
