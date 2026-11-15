# SH-003 Standard toolbar

## 1. ID & name
`SH-003` Standard toolbar

## 2. Purpose
Always-available toolbar with navigation, file, New Query, clipboard, undo/redo, quick find and
window shortcuts.

## 3. Phase / Priority
Phase 1. Priority: must.

## 4. Layout
First toolbar row, left-aligned, 28 px high, 16×16 icons, icon-only except **New Query** which
shows icon and text. A drag grip (dotted handle) is at the left end; an overflow chevron at the
right end appears when the window is too narrow.

```
⋮ [◀▾][▶] | [New▾][Open][Save][SaveAll] | [📄 New Query] | [Cut][Copy][Paste] | [Undo▾][Redo▾] | [ActMon] | [🔍 find combo            ▾] | [SolExp][Props][Window▾] ▾
   1   2      3     4     5     6            7                 8    9    10        11     12       13          14                             15     16    17
```

The reference screenshots show the same grouping. Its extra buttons for other server types
(four multidimensional query buttons) and for a project "new item" split button are not carried
over; see out-of-scope. `UNSPECIFIED (OQ-003)`: the source has no button-by-button list for this
toolbar, so the tooltips and the exact meaning of some icons are best guesses.

## 5. Controls

| # | Control | Type | Tooltip / label | Default | Enabled when | Behavior |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | Navigate Backward | split button | Navigate Backward (Ctrl+-) | disabled | navigation history has a previous entry | Click: go back. Arrow: list of recent locations. |
| 2 | Navigate Forward | button | Navigate Forward (Ctrl+Shift+-) | disabled | history has a next entry | Go forward. |
| 3 | New File | split button | New File † | enabled | always | Click: File ▸ New ▸ File. Arrow: New ▸ submenu items. |
| 4 | Open File | button | Open File (Ctrl+O) | enabled | always | File ▸ Open ▸ File. |
| 5 | Save | button | Save `<name>` (Ctrl+S) | disabled | active document savable | File ▸ Save. |
| 6 | Save All | button | Save All (Ctrl+Shift+S) | disabled | any document open | File ▸ Save All. |
| 7 | New Query | button with text | `New Query` — tooltip New Query (Ctrl+N) | enabled | always | File ▸ New ▸ Query with Current Connection. Uses, in order: active editor's connection; server of the node selected in OE (and that node's database); otherwise DLG-001. |
| 8 | Cut | button | Cut (Ctrl+X) | disabled | Edit ▸ Cut enabled | |
| 9 | Copy | button | Copy (Ctrl+C) | disabled | Edit ▸ Copy enabled | |
| 10 | Paste | button | Paste (Ctrl+V) | disabled | Edit ▸ Paste enabled | |
| 11 | Undo | split button | Undo (Ctrl+Z) | disabled | undo history | Arrow lists undo steps; choosing step *n* undoes *n* steps. |
| 12 | Redo | split button | Redo (Ctrl+Y) | disabled | redo history | Same for redo. |
| 13 | Activity Monitor | button | Activity Monitor (Ctrl+Alt+A) | enabled | P2-002 implemented | Opens Activity Monitor for the OE-selected server; if none, DLG-001. Hidden in phase 1. |
| 14 | Find | editable combo, 220 px | placeholder empty; tooltip Find (Ctrl+/ focuses) † | empty | always | Enter searches the active text editor forward for the typed text (same engine as Quick Find, P2-006; phase 1 implements plain forward search). Drop-down holds the last 20 search strings. |
| 15 | Solution Explorer | button | Solution Explorer (Ctrl+Alt+L) | hidden until P2-005 | | View ▸ Solution Explorer. |
| 16 | Properties Window | button | Properties Window (F4) | enabled | always | View ▸ Properties Window. |
| 17 | Other windows | drop-down button | — | enabled | always | Menu: Object Explorer, Object Explorer Details, Registered Servers, Template Explorer, Output, Error List (same commands as View). † |

## 6. Menus & context menus
- Right-click on the toolbar: toolbar visibility list (SH-001 §6).
- Overflow chevron: shows the buttons that do not fit, in order, as a vertical menu.

## 7. Behavior
1. Enabled state is re-evaluated when focus changes, the active document changes, a selection
   changes, or the clipboard changes.
2. Tooltips appear after 500 ms hover and include the shortcut in parentheses when the option
   "Show shortcut keys in ScreenTips" is on (default on †).
3. The toolbar can be dragged by its grip to another row or position within the toolbar area;
   position persists. Floating toolbars are not supported †.
4. New Query when the OE selection is inside a database opens the editor with that database
   selected (documented behavior of New Query from a database node).
5. If New Query needs a connection and DLG-001 is canceled, no editor is opened.
6. The new editor inherits the status bar color of the server node it came from (QE-007).

## 8. Keyboard shortcuts
Ctrl+N, Ctrl+O, Ctrl+S, Ctrl+Shift+S, Ctrl+X, Ctrl+C, Ctrl+V, Ctrl+Z, Ctrl+Y, Ctrl+-,
Ctrl+Shift+-, Ctrl+/ (focus Find combo), F4, Ctrl+Alt+A.

## 9. SQL it runs
None directly.

## 10. Linux adaptation
None.

## 11. Acceptance criteria
- [ ] The toolbar shows the controls in the order of the table, with separators between the groups shown in the wireframe.
- [ ] New Query is the only button with a text label.
- [ ] With no document open, Save, Save All, Cut, Copy, Paste, Undo, Redo are disabled.
- [ ] Clicking New Query with a server selected in OE opens a connected editor without showing the Connect dialog.
- [ ] Clicking New Query with a database node selected opens the editor with that database in the database selector.
- [ ] Clicking New Query with nothing connected opens the Connect dialog; Cancel opens no editor.
- [ ] Typing text in the Find combo and pressing Enter selects the next match in the active editor.
- [ ] Narrowing the window moves trailing buttons into the overflow menu instead of clipping them.

## 12. Dependencies
SH-001, SH-002, QE-001, QE-005, OE-001.

## 13. Sources
- https://learn.microsoft.com/ssms/tutorials/ssms-configuration (screenshot `toolbar.png`)
- https://learn.microsoft.com/ssms/f1-help/database-engine-query-editor-sql-server-management-studio (screenshot `editor-toolbar.png` shows the Standard toolbar above)
- https://learn.microsoft.com/ssms/object/manage-objects-by-using-object-explorer (New Query from server or database)
- https://learn.microsoft.com/ssms/menu-help/customize-toolbars-page
- https://learn.microsoft.com/ssms/sql-server-management-studio-keyboard-shortcuts
