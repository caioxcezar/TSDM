# SH-007 Keyboard shortcuts

## 1. ID & name
`SH-007` Keyboard shortcuts (default scheme)

## 2. Purpose
The complete default key map, the chord mechanism, and the user-assignable query shortcuts.
Every other spec's shortcut section is a subset of this table; this file wins on conflict.

## 3. Phase / Priority
Phase 1. Priority: must for the tables marked M; should for S; could for C. Shortcuts for
phase 2 features are reserved now so they are never reused.

## 4. Layout
No UI of its own. Shortcuts are shown in menus and tooltips, and edited in DLG-010
(Environment ▸ Keyboard).

## 5. Controls
None.

## 6. Menus & context menus
None.

## 7. Behavior
1. **Single scheme.** TSDM ships one scheme named `Default`, equivalent to the reference app's
   default scheme. The source describes this scheme as closely following a common IDE key map.
2. **Chords.** A two-step shortcut such as `Ctrl+K, Ctrl+C` works like this: after the first
   key, the status bar shows a waiting message (SH-005) and the next key press completes or
   cancels the chord. In the second step the Ctrl modifier is optional when the table lists
   both forms. Esc cancels. Timeout: none.
3. **Scope.** A shortcut is evaluated in the scope of the focused element first (grid, text
   editor, tree), then document, then global. Example: F5 executes in a query editor and
   refreshes in Object Explorer; Ctrl+C copies cells in a grid and text in an editor.
4. **Query shortcuts.** Alt+F1, Ctrl+F1 and Ctrl+0…Ctrl+9 run a configured stored procedure or
   statement text (DLG-010, Keyboard ▸ Query Shortcuts). The current selection in the editor is
   appended as the argument, separated by a space. The call runs on the editor's connection and
   its output goes to the results pane like any execution. Defaults: Alt+F1 `sp_help`, Ctrl+1
   `sp_who`, Ctrl+2 `sp_lock`; Ctrl+F1 and Ctrl+3…Ctrl+0 empty. Changes apply to editors opened
   afterwards. An empty slot does not claim its key in that editor: the key falls through to the
   next scope, so empty Ctrl+F1 still opens the online documentation home. With no outer binding
   (Ctrl+3…Ctrl+0 by default) the key does nothing.
5. **Source and conflicts.** This table follows the live version 22 shortcut page (saved in
   `research/live/ssms_sql-server-management-studio-keyboard-shortcuts.txt`), which supersedes
   the older snapshot (the snapshot listed obsolete bindings such as Ctrl+Shift+Alt+L for the
   estimated plan). Where the two agree, both are cited. Remaining overlaps are resolved by
   scope: **Ctrl+W** selects the current word in a text editor (documented in both versions)
   and closes the document when focus is on a tab or any non-text document (the version 22 tab
   menu shows `Close Ctrl+W`); **Ctrl+M** alone toggles Include Actual Execution Plan and is
   also the first key of the outlining chords, so after Ctrl+M TSDM waits 250 ms for a second
   key and runs the single-key command if none arrives.
6. **Ctrl+D.** The version 22 Edit menu shows `Duplicate Ctrl+D` while the Query menu shows
   `Results to Grid Ctrl+D` (M-EDIT-QE, M-QUERY-RESULTSTO-QE). TSDM binds Ctrl+D to Results to
   grid only, because it is the documented SQL Editor shortcut; Duplicate has no default binding.
7. **Rebinding.** Every command can be rebound; a binding already in use shows which command
   holds it and asks before reassigning. "Reset" restores this table.

### 7.1 Global and window management (M)
| Action | Shortcut |
| --- | --- |
| Focus the menu bar | Alt |
| Context menu for the focused item | Shift+F10 or Menu key |
| Close menu/dialog, cancel operation, return focus to document | Esc |
| New query with current connection | Ctrl+N |
| New file | Ctrl+Alt+N |
| New project | Ctrl+Shift+N |
| Open file | Ctrl+O |
| Open project/solution | Ctrl+Shift+O |
| Add new item / add existing item to project | Ctrl+Shift+A / Shift+Alt+A |
| Save / Save all | Ctrl+S / Ctrl+Shift+S |
| Print | Ctrl+P |
| Exit | Alt+F4 |
| Close current document | Ctrl+F4; Ctrl+W outside text editors |
| Restore closed tab | Ctrl+K, Ctrl+Z (Window menu and tab menu, C-TAB) |
| Close current tool window | Shift+Esc |
| Full screen toggle | Shift+Alt+Enter |
| Presenter mode toggle (not rebindable) | Ctrl+Shift+F5 |
| Next / previous document | Ctrl+F6 / Ctrl+Shift+F6 |
| Document navigator forward / back | Ctrl+Tab / Ctrl+Shift+Tab |
| Tool window navigator forward / back | Alt+F7 / Shift+Alt+F7 |
| Next / previous tool window | Alt+F6 / Shift+Alt+F6 |
| Next / previous pane in a query editor or split view | F6 / Shift+F6 |
| Dock menu | Alt+- |
| List of open documents | Ctrl+Alt+Down |
| Object Explorer | F8 |
| Object Explorer Details | F7 |
| Registered Servers | Ctrl+Alt+G |
| Template Explorer | Ctrl+Alt+T |
| Solution Explorer | Ctrl+Alt+L |
| Properties window | F4 |
| Output window | Ctrl+Alt+O |
| Error List | Ctrl+\, Ctrl+E (or Ctrl+\, E) |
| Next entry in Error List | Ctrl+Shift+F12 |
| Bookmarks window | Ctrl+K, Ctrl+W |
| Activity Monitor | Ctrl+Alt+A |
| Help | F1 |
| Online documentation home | Ctrl+F1 |
| Navigate backward / forward | Ctrl+- / Ctrl+Shift+- |

### 7.2 Query execution (M)
| Action | Shortcut |
| --- | --- |
| Execute selection, or whole editor when nothing is selected | F5; also Ctrl+E and Alt+X (the version 22 Query menu and editor menu display `Alt+X`, M-QUERY-QE) |
| Parse selection or whole editor | Ctrl+F5 |
| Cancel the executing query | Alt+Break (Linux: Alt+Pause, and the alternate Alt+End; see section 10) |
| Display estimated execution plan | Ctrl+L |
| Include actual execution plan | Ctrl+M |
| Include client statistics | Shift+Alt+S |
| Results to grid | Ctrl+D |
| Results to text | Ctrl+T |
| Results to file | Ctrl+Shift+F |
| Show/hide results pane | Ctrl+R |
| Toggle focus between editor and results | F6 |
| IntelliSense enabled toggle | Ctrl+B, Ctrl+I |
| Specify values for template parameters | Ctrl+Shift+M |
| Focus Available Databases | Ctrl+U |
| Open server in Object Explorer | Alt+F8 |
| Query shortcut `sp_help` | Alt+F1 |
| Query shortcut (empty by default) | Ctrl+F1 |
| Query shortcuts 1–10 | Ctrl+1 … Ctrl+9, Ctrl+0 |

### 7.3 Results grid (M)
| Action | Shortcut |
| --- | --- |
| Copy selected cells | Ctrl+C |
| Copy with headers | Ctrl+Shift+C |
| Select all cells | Ctrl+A |
| Move cell focus | Arrow keys, Home/End, Ctrl+Home/Ctrl+End, PageUp/PageDown |
| Extend selection | Shift+movement key |
| Next / previous result pane tab (TSDM addition) | Ctrl+PageDown / Ctrl+PageUp |

### 7.4 Caret movement and selection (M)
| Action | Shortcut |
| --- | --- |
| Character left/right, line up/down | Arrow keys |
| Word left / right | Ctrl+Left / Ctrl+Right |
| Line start / end | Home / End |
| Document start / end | Ctrl+Home / Ctrl+End |
| Page up / down | PageUp / PageDown |
| Top / bottom of visible window | Ctrl+PageUp / Ctrl+PageDown |
| Scroll one line without moving caret | Ctrl+Up / Ctrl+Down |
| Extend selection by any movement above | Shift+that key |
| Column (box) selection | Shift+Alt+Arrow keys, Shift+Alt+Home/End |
| Column selection by word | Ctrl+Shift+Alt+Left / Right |
| Select all | Ctrl+A |
| Select current word | Ctrl+W |
| Go to matching brace / select to it | Ctrl+] / Ctrl+Shift+] |
| Select from caret to last "navigate back" location | Ctrl+= |
| Swap selection anchor and end | Ctrl+K, Ctrl+A |
| Go to line | Ctrl+G |

### 7.5 Editing (M)
| Action | Shortcut |
| --- | --- |
| Undo | Ctrl+Z (also Alt+Backspace, version 21) |
| Redo | Ctrl+Y (shown in the version 22 Edit menu, M-EDIT-NC) and Ctrl+Shift+Z (version 22 shortcut page); also Shift+Alt+Backspace (version 21) |
| Cut / Copy / Paste | Ctrl+X / Ctrl+C / Ctrl+V (also Shift+Del / Ctrl+Insert / Shift+Insert) |
| Cycle clipboard ring | Ctrl+Shift+V (S) |
| Delete char right / left | Delete / Backspace |
| Delete word right / left | Ctrl+Delete / Ctrl+Backspace |
| New line | Enter, Shift+Enter |
| Insert blank line above / below | Ctrl+Enter / Ctrl+Shift+Enter |
| Indent / outdent | Tab / Shift+Tab |
| Comment selection | Ctrl+K, Ctrl+C |
| Uncomment selection | Ctrl+K, Ctrl+U |
| Uppercase / lowercase selection | Ctrl+Shift+U / Ctrl+Shift+L |
| Format SQL (selection or document) | Ctrl+K, Ctrl+Q (P2-018) |
| Transpose line with next | Shift+Alt+T (C) |
| Delete horizontal white space | Ctrl+K, Ctrl+\ (C) |
| Move selected lines up / down | Alt+Up / Alt+Down (M-EDIT-ADVANCED-QE) |
| Toggle line comment / block comment | Ctrl+/ / Ctrl+Shift+/ (M-EDIT-ADVANCED-QE) |
| Word wrap toggle | Ctrl+E, Ctrl+W |
| Expand selection / expand selection to line | Shift+Alt+= / Shift+Alt+E (C) |
| Duplicate line or selection | none (the reference binds Ctrl+D, which TSDM keeps for Results to grid; see rule 6) |
| Show white space | Ctrl+R, Ctrl+W |
| Insert/overtype toggle | Insert |
| Delete all text in the document | Ctrl+Shift+Del (C) |

### 7.6 Bookmarks and outlining (S)
| Action | Shortcut |
| --- | --- |
| Toggle bookmark | Ctrl+K, Ctrl+K |
| Next / previous bookmark | Ctrl+K, Ctrl+N / Ctrl+K, Ctrl+P |
| Next / previous bookmark in folder | Ctrl+Shift+K, Ctrl+Shift+N / Ctrl+Shift+K, Ctrl+Shift+P (C) |
| Clear bookmarks | Ctrl+K, Ctrl+L |
| Toggle outlining expansion at caret | Ctrl+M, Ctrl+M |
| Toggle all outlining | Ctrl+M, Ctrl+L |
| Collapse to definitions | Ctrl+M, Ctrl+O |
| Collapse all / expand all | Ctrl+M, Ctrl+A / Ctrl+M, Ctrl+X |
| Hide selection | Ctrl+M, Ctrl+H (C) |
| Stop hiding current | Ctrl+M, Ctrl+U (C) |
| Stop outlining | Ctrl+M, Ctrl+P |

### 7.7 IntelliSense and snippets (M / S)
| Action | Shortcut |
| --- | --- |
| List members | Ctrl+J |
| Complete word | Ctrl+Space, Alt+Right |
| Quick info | Ctrl+K, Ctrl+I |
| Parameter info | Ctrl+Shift+Space |
| Refresh local cache | Ctrl+Shift+R |
| Switch between automatic and tab-only completion | Ctrl+Alt+Space (M-EDIT-INTELLISENSE-QE) |
| Jump between syntax pairs | Ctrl+] |
| Insert snippet | Ctrl+K, Ctrl+X (S) |
| Surround with | Ctrl+K, Ctrl+S (S) |
| Code Snippets Manager | Ctrl+K, Ctrl+B (S) |
| Go to definition / find references | F12 / Shift+F12 (C) |

### 7.8 Search (S)
| Action | Shortcut |
| --- | --- |
| Quick Find | Ctrl+F |
| Quick Replace | Ctrl+H |
| Replace in Files | Ctrl+Shift+H |
| Find next / previous | F3 / Shift+F3 |
| Find next / previous occurrence of selection | Ctrl+F3 / Ctrl+Shift+F3 |
| Incremental search / reverse | Ctrl+I / Ctrl+Shift+I |
| Next / previous issue in file | Alt+PageDown / Alt+PageUp (M-EDIT-GOTO-QE) |
| Toggle search up / whole word / wildcard in Find | Alt+F3, B / Alt+F3, W / Alt+F3, P (C) |
| Stop Find in Files | Alt+F3, S (C) |

### 7.9 Trees (Object Explorer and others) (M)
| Action | Shortcut |
| --- | --- |
| Expand / collapse node | Right / Left, numeric + / - |
| Expand all below | numeric * |
| Scroll without changing selection | Ctrl+Up / Ctrl+Down |
| Rename | F2 |
| Delete | Del |
| Refresh | F5 |
| Properties (TSDM addition) | Alt+Enter |
| Default action (same as double-click) | Enter |

### 7.10 Object Explorer Details (S)
| Action | Shortcut |
| --- | --- |
| Toggle between list and property pane | F6 |
| Resize the splitter | Tab to it, then Up / Down |
| Copy property value / name and value | Ctrl+C / Ctrl+Shift+C |

### 7.11 Activity Monitor (phase 2)
| Action | Shortcut |
| --- | --- |
| Open / close | Ctrl+Alt+A / Shift+Esc (version 22; Ctrl+F4 in version 21) |
| Refresh | F5 |
| Filter | Ctrl+Shift+F |
| Cycle panes | F6 |
| Expand/collapse selected pane, all panes | Ctrl + +/- , +/- |
| Copy row / copy cell | Ctrl+C / Ctrl+Shift+C |
| Open column filter drop-down | Alt+Down |

### 7.12 Not carried over
Shortcuts for the web browser window, replication monitor and conflict viewer, graphical query
designer, form designer nudging, the profiler launcher (Ctrl+Alt+P), Task List and Toolbox are
omitted because those features are out of scope.

## 8. Keyboard shortcuts
This file is the table.

## 9. SQL it runs
Query shortcuts send `<configured text> <selected text>` as one batch when that concatenation is
valid T-SQL (for example `SELECT TOP 100 * FROM dbo.Orders` or `sp_whoisactive @get_plans = 1`).
When the shortcut invokes a stored procedure and the unquoted selection would cause a T-SQL syntax
error or lose delimiters around a dotted identifier (for example selecting `dbo.Orders`,
`[dbo].[Orders]`, or `dbo.MyProc` and pressing Alt+F1), TSDM wraps the trimmed selection as a
Unicode string literal: `sp_help N'dbo.Orders'`. Selections that are already quoted (`'dbo.Orders'`)
or pass named parameters (`@objname = 'dbo.Orders'`) are sent as typed.

## 10. Linux adaptation
- **Cancel.** The Break key is the same physical key as Pause; toolkits report `Alt+Pause`.
  Many laptops lack it, so TSDM adds a second default, `Alt+End` (unused in the reference's
  table and rarely grabbed by desktops), and always offers the toolbar button.
- **Desktop conflicts.** Common desktop bindings that collide with this table: Alt+F4 (same
  meaning, fine), Alt+F7/Alt+F8 (window move/resize on some desktops), Ctrl+Alt+T (terminal),
  Ctrl+Alt+L (lock screen), Ctrl+Alt+Down (workspace switch), Alt+F1/Alt+F2 (launchers). The
  desktop wins when it grabs the key. TSDM detects nothing; instead the Keyboard options page
  shows a static note listing these and every such command is reachable from a menu.
- **Numeric keypad** bindings also accept the main-row `+`, `-`, `*` with Shift where needed.
- **Menu key** opens context menus in addition to Shift+F10.

## 11. Acceptance criteria
- [ ] Every shortcut in tables 7.1–7.5 and 7.9 triggers the named command in the stated scope.
- [ ] F5 executes in a focused query editor and refreshes in a focused Object Explorer.
- [ ] Ctrl+K followed by Ctrl+C comments the selection; Ctrl+K followed by Esc does nothing and clears the status message.
- [ ] Ctrl+K, C (second key without Ctrl) also comments.
- [ ] Selecting a table name and pressing Alt+F1 executes `sp_help <name>` and shows its result sets.
- [ ] Assigning `sp_whoisactive` to Ctrl+3 in Options makes Ctrl+3 run it in editors opened afterwards.
- [ ] Rebinding Execute to another key updates the Query menu and the toolbar tooltip.
- [ ] Alt+Pause and Alt+End both cancel a running query.
- [ ] Ctrl+W selects the current word in a query editor and closes the active document when its tab or non-text content has focus. Verify this behavior in Object Explorer Details under [OE-008 §11](../object-explorer/OE-008-details.md#11-acceptance-criteria).
- [ ] Ctrl+Alt+N opens the New File dialog; Ctrl+Shift+F5 toggles presenter mode.
- [ ] Menu key opens the same context menu as right-click on the focused tree node.
- [ ] Reset restores all defaults in this file.

## 12. Dependencies
SH-002, DLG-010, QE-002, QE-003.

## 13. Sources
- Reference captures (version 22.12): `docs/reference-captures/menus.md` (shortcut text of every menu row), `context-menus.md` C-TAB, C-EDITOR; `options.md` Environment ▸ Keyboard ▸ Query Shortcuts.
- https://learn.microsoft.com/ssms/sql-server-management-studio-keyboard-shortcuts (live version 22 page and the repository snapshot)
- https://learn.microsoft.com/ssms/presenter-mode
- https://learn.microsoft.com/ssms/scripting/format-t-sql
- https://learn.microsoft.com/ssms/scripting/complete-word-intellisense
- Screenshot `research/screenshots/tab context menu.png` (Close Ctrl+W).
- https://learn.microsoft.com/ssms/menu-help/options-environment-keyboard-page
- https://learn.microsoft.com/ssms/customize-menus-and-shortcut-keys
- https://learn.microsoft.com/ssms/f1-help/database-engine-query-editor-sql-server-management-studio
- https://learn.microsoft.com/ssms/object/object-explorer-details-pane
- https://learn.microsoft.com/ssms/release-notes-22
