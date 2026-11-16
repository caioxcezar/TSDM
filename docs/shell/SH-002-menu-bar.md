# SH-002 Menu bar

## 1. ID & name
`SH-002` Menu bar

## 2. Purpose
Defines every top-level menu, every item, its order, separators, submenus, shortcut and enabled
state. Other specs reference commands by the names used here.

## 3. Phase / Priority
Phase 1. Priority: must. Items marked `P2` are added with the phase 2 spec named in the row.

## 4. Layout
A single row directly under the title bar. Version 22 top-level menus, in order (screenshots
`help menu option.png`, `git menu option.png`, `color-theme-options.png`):

```
File   Edit   View   Query   Git   Project   Tools   Extensions   Window   Help      [🔍 Search ▾]
```

TSDM shows:

```
File   Edit   View   Query   Project   Tools   Window   Help
```

- **Git** (source control) and **Extensions** (extension marketplace) are out of scope and not
  shown.
- **Query** is visible only while a query editor is the active document (version 22 screenshots
  show it with an editor active and without it when Options or Object Explorer has focus).
- **Project** is always visible; its items are disabled until P2-005 is implemented.
- While the Table Designer is active a **Table Designer** menu appears after Query's position
  (screenshot `media/design-tables/new-table2.png`).
- Mnemonics: `Alt+<first letter>` opens the menu.

## 5. Controls
Each menu item is a control of type *menu item* (or *check item*, *submenu*). The tables in
section 6 give label, shortcut, enabled condition and behavior.

Evidence: version 22 screenshots show the complete **Help** menu and the lower part of the
**Tools** menu; version 21 screenshots show the **View** menu; documentation names individual
File, Edit, Query and Window items. Rows marked `†` are best guesses (`UNSPECIFIED (OQ-002)`):
no screenshot or page shows the full File, Edit, Window or Query menu.

## 6. Menus & context menus

`---` is a separator. "QE" means "a query editor is the active document".

### File (`&File`)
| # | Item | Shortcut | Enabled when | Behavior |
| --- | --- | --- | --- | --- |
| 1 | Connect Object Explorer... | | always | Opens DLG-001 targeting Object Explorer. |
| 2 | Disconnect Object Explorer | | OE has a selected server | Disconnects that server node (OE-001). |
| --- | | | | |
| 3 | New ▸ | | always | Submenu below. |
| 4 | Open ▸ | | always | Submenu below. |
| --- | | | | |
| 5 | Close | Ctrl+F4 | a document is active | Closes the active document (save prompt, QE-001). |
| 6 | Close Solution † | | a solution is open | P2-005. |
| --- | | | | |
| 7 | Save `<document name>` | Ctrl+S | active document is savable | Saves; first save opens Save File As. |
| 8 | Save `<document name>` As... | | same | Save File As dialog (QE-001). |
| 9 | Save All | Ctrl+Shift+S | any open document | Saves every modified document. |
| --- | | | | |
| 10 | Page Setup... † | | QE | Print page settings. |
| 11 | Print... | Ctrl+P | QE or results focused | Prints editor text or the focused results pane. |
| --- | | | | |
| 12 | Recent Files ▸ | | list not empty | Up to 10 file paths, most recent first; click opens. |
| 13 | Recent Projects and Solutions ▸ † | | list not empty | P2-005. |
| --- | | | | |
| 14 | Exit | Alt+F4 | always | SH-001 closing flow. |

**File ▸ New**
| # | Item | Shortcut | Behavior |
| --- | --- | --- | --- |
| 1 | Query with Current Connection | Ctrl+N | New query editor using the active editor's connection, or the server selected in OE; if neither exists, opens DLG-001. |
| 2 | Database Engine Query | | Opens DLG-001, then a new editor on that connection (allows a custom status bar color). |
| --- | | | |
| 3 | File... | Ctrl+Alt+N | New File dialog (shortcut documented in version 22): choose `SQL Query` or `Text File` †. |
| 4 | Project... | Ctrl+Shift+N | P2-005. |

**File ▸ Open**
| # | Item | Shortcut | Behavior |
| --- | --- | --- | --- |
| 1 | File... | Ctrl+O | Open File dialog; `.sql` opens a query editor and prompts for a connection; `.sqlplan` opens a plan (P2-001); anything else opens as text. |
| 2 | Project/Solution... | Ctrl+Shift+O | P2-005. |
| 3 | Folder... † | | Not implemented in phase 1; hidden. |

### Edit (`&Edit`)
| # | Item | Shortcut | Enabled when |
| --- | --- | --- | --- |
| 1 | Undo | Ctrl+Z | editor has undo history |
| 2 | Redo | Ctrl+Y | editor has redo history |
| --- | | | |
| 3 | Cut | Ctrl+X | selection in an editable control |
| 4 | Copy | Ctrl+C | selection exists |
| 5 | Paste | Ctrl+V | clipboard has text and target editable |
| 6 | Delete | Del | selection or deletable node |
| --- | | | |
| 7 | Select All | Ctrl+A | text or grid focused |
| --- | | | |
| 8 | Find and Replace ▸ | | always (P2-006 for the *in Files* items) |
| 9 | Go To... | Ctrl+G | text editor focused |
| --- | | | |
| 10 | Insert File as Text... † | | text editor focused |
| --- | | | |
| 11 | Advanced ▸ | | text editor focused |
| 12 | Bookmarks ▸ | | text editor focused |
| 13 | Outlining ▸ | | text editor focused |
| 14 | IntelliSense ▸ | | QE |

**Edit ▸ Find and Replace**: Quick Find (Ctrl+F), Quick Replace (Ctrl+H), Find in Files
(Ctrl+Shift+F is *not* used here because it is Results to File; no default binding †), Replace in
Files (Ctrl+Shift+H).

**Edit ▸ Advanced** (items documented across the formatting, shortcut and formatter pages)
| Item | Shortcut |
| --- | --- |
| Format SQL | Ctrl+K, Ctrl+Q (P2-018; version 22.7+) |
| Tabify Selection | |
| Untabify Selection | |
| Make Uppercase | Ctrl+Shift+U |
| Make Lowercase | Ctrl+Shift+L |
| Delete Horizontal White Space | Ctrl+K, Ctrl+\ |
| View White Space | Ctrl+R, Ctrl+W |
| Word Wrap | (no default shortcut) |
| Incremental Search | Ctrl+I |
| Comment Selection | Ctrl+K, Ctrl+C |
| Uncomment Selection | Ctrl+K, Ctrl+U |
| Increase Line Indent | Tab |
| Decrease Line Indent | Shift+Tab |

**Edit ▸ Bookmarks**: Toggle Bookmark (Ctrl+K, Ctrl+K), Previous Bookmark (Ctrl+K, Ctrl+P), Next
Bookmark (Ctrl+K, Ctrl+N), Clear Bookmarks (Ctrl+K, Ctrl+L).

**Edit ▸ Outlining**: Toggle Outlining Expansion (Ctrl+M, Ctrl+M), Toggle All Outlining
(Ctrl+M, Ctrl+L), Stop Outlining (Ctrl+M, Ctrl+P), Start Automatic Outlining †.

**Edit ▸ IntelliSense**
| Item | Shortcut |
| --- | --- |
| List Members | Ctrl+J |
| Parameter Info | Ctrl+Shift+Space |
| Quick Info | Ctrl+K, Ctrl+I |
| Complete Word | Ctrl+Space |
| Refresh Local Cache | Ctrl+Shift+R |
| Insert Snippet... | Ctrl+K, Ctrl+X (P2-007) |
| Surround With... | Ctrl+K, Ctrl+S (P2-007) |

### View (`&View`)
Order and shortcuts taken from the reference screenshot of this menu.

| # | Item | Shortcut | Behavior |
| --- | --- | --- | --- |
| 1 | Object Explorer | F8 | Shows and focuses OE (OE-001). |
| 2 | Object Explorer Details | F7 | Opens/focuses OED (OE-008). |
| 3 | Registered Servers | Ctrl+Alt+G | P2-004. |
| 4 | Template Explorer | Ctrl+Alt+T | P2-003. |
| --- | | | |
| 5 | Solution Explorer | Ctrl+Alt+L | P2-005. |
| --- | | | |
| 6 | Bookmark Window | Ctrl+K, Ctrl+W | Lists bookmarks; `could` priority. |
| --- | | | |
| 7 | Error List | Ctrl+\, Ctrl+E | IntelliSense error list (QE-004). |
| 8 | Output | Ctrl+Alt+O | Output window (text log with channel selector). |
| 9 | Find Results ▸ | | P2-006: Find Results 1, Find Results 2. |
| 10 | Other Windows ▸ | | Activity Monitor is *not* here; contains nothing in phase 1 and is hidden while empty. |
| --- | | | |
| 11 | Toolbars ▸ | | Check list: SQL Editor, Standard, Table Designer, Text Editor. |
| 12 | Full Screen | Shift+Alt+Enter | Toggle. |
| 12a | Presenter Mode ▸ | | Toggle Presenter Mode (Ctrl+Shift+F5), Edit Presenter Mode Settings, Restore Default Font Settings (documented; `could`, SH-001). |
| --- | | | |
| 13 | Navigate Backward | Ctrl+- | Previous caret location in navigation history. |
| 14 | Navigate Forward | Ctrl+Shift+- | Next location. |
| --- | | | |
| 15 | Properties Window | F4 | SH-008. |
| --- | | | |
| 16 | Refresh | F5 | Refreshes the focused tool window node. Disabled when a query editor has focus (F5 executes there). |

Omitted from the reference menu on purpose: Task List, Toolbox, Next/Previous Task, All Windows
(out of scope or redundant with Window ▸ Windows...).

### Query (`&Query`) — only with QE active
Items and shortcuts follow the documented editor toolbar and context menu.

| # | Item | Shortcut | Type | Behavior |
| --- | --- | --- | --- | --- |
| 1 | Connection ▸ | | submenu | Connect, Disconnect, Disconnect All Queries, Change Connection... (QE-005). |
| 2 | Open Server in Object Explorer | Alt+F8 | item | Connects OE to the editor's server and selects its database. |
| --- | | | | |
| 3 | Specify Values for Template Parameters... | Ctrl+Shift+M | item | P2-003. |
| --- | | | | |
| 4 | Execute | F5 | item | QE-003. |
| 5 | Cancel Executing Query | Alt+Break | item | QE-003. |
| 6 | Parse | Ctrl+F5 | item | QE-003. |
| --- | | | | |
| 7 | Display Estimated Execution Plan | Ctrl+L | item | P2-001. |
| 8 | IntelliSense Enabled | Ctrl+B, Ctrl+I | check | QE-004. |
| --- | | | | |
| 9 | Include Actual Execution Plan | Ctrl+M | check | P2-001. |
| 10 | Include Live Query Statistics | | check | P2-001 (`could`). |
| 11 | Include Client Statistics | Shift+Alt+S | check | QE-006. |
| --- | | | | |
| 12 | Results ▸ | | submenu | Results to Grid (Ctrl+D), Results to Text (Ctrl+T), Results to File (Ctrl+Shift+F). Radio group. The version 22 page names the submenu `Results`; older screenshots show `Results To`. |
| 13 | SQLCMD Mode | | check | P2-008. |
| --- | | | | |
| 14 | Query Options... | | item | QE-008. |

Not carried over: Trace Query in Profiler, Analyze Query in Tuning Advisor, Design Query in
Editor (out of scope).

### Project (`&Project`) — all rows † and P2-005
Add New Item... (Ctrl+Shift+A) · Add Existing Item... (Shift+Alt+A) · --- · Properties.

### Tools (`&Tools`)
Version 22 screenshot (`image_0005.png`, top of the menu cut off) shows, from the visible top:
Manage Preview Features · --- · SQL Server Profiler · Database Engine Tuning Advisor ·
Azure-SSIS Integration Runtime ▸ · --- · Code Snippets Manager... (Ctrl+K, Ctrl+B) · --- ·
External Tools... · --- · Theme ▸ · Editor Appearance ▸ · Import and Export Settings... ·
Customize... · Options.... Items above "Manage Preview Features" are not visible
(`UNSPECIFIED (OQ-002)`).

TSDM keeps:

| # | Item | Shortcut | Behavior |
| --- | --- | --- | --- |
| 1 | Code Snippets Manager... | Ctrl+K, Ctrl+B | P2-007. |
| --- | | | |
| 2 | Theme ▸ | | Light, Dark, ---, Use system setting (radio; SH-001). |
| 3 | Editor Appearance ▸ † | | Match Theme (default), Light, Dark (`could`; values from the settings screenshot "Editor Appearance: Match Theme"). |
| 4 | Options... | | DLG-010. |

Dropped: Manage Preview Features, profiler, tuning advisor, cloud integration runtime, External
Tools, Import and Export Settings, Customize (all out of scope). Activity Monitor is reached from
the Standard toolbar, Object Explorer and Ctrl+Alt+A, as in the reference.

### Window (`&Window`) — rows 1–10 †
| # | Item | Shortcut | Enabled when | Behavior |
| --- | --- | --- | --- | --- |
| 1 | New Window † | | QE | Second view of the same document. `could`. |
| 2 | Split | | text editor active | Splits the editor into two panes; toggles to Remove Split. |
| --- | | | | |
| 3 | Float | | a window is active | SH-006. |
| 4 | Dock | | active window is floating | SH-006. |
| 5 | Dock as Tabbed Document | | active is a tool window | SH-006. |
| 6 | Auto Hide | | active is a docked tool window | SH-006. |
| 7 | Hide | Shift+Esc | active is a tool window | SH-006. |
| --- | | | | |
| 8 | Auto Hide All | | any docked tool window | Documented in the source. |
| 9 | New Horizontal Tab Group | | ≥2 documents in the group | SH-006. |
| 10 | New Vertical Tab Group | | ≥2 documents in the group | SH-006. |
| 11 | Move to Next Tab Group / Move to Previous Tab Group | | ≥2 tab groups | SH-006. |
| 12 | Close All Documents | | any document | Save prompt, then closes all. |
| --- | | | | |
| 13 | Reset Window Layout | | always | Confirmation, then default layout (documented). |
| --- | | | | |
| 14 | `1 <title>` … `9 <title>` | | documents open | Radio list of the first nine documents; check on the active one. |
| 15 | Windows... | | documents open | Dialog listing all documents with Activate, Save, Close Window(s). |

### Help (`&Help`)
Version 22 screenshot (`help menu option.png`) shows the complete menu: View Help (Ctrl+F1) ·
Getting Started · Tips and Tricks · --- · Send Feedback ▸ · --- · Check for Updates · Release
Notes · Roadmap · --- · Check Service Status · Privacy ▸ · --- · Close Idle SQL Connections ·
Clear Entra ID Token Cache · --- · About.... TSDM keeps:

| # | Item | Shortcut | Behavior |
| --- | --- | --- | --- |
| 1 | View Help | Ctrl+F1 | Opens TSDM documentation in the default browser. |
| 2 | Getting Started | | Opens the getting-started page of TSDM's documentation. |
| 3 | Tips and Tricks | | Opens the tips page of TSDM's documentation. |
| --- | | | |
| 4 | Release Notes | | Opens TSDM's release notes. |
| --- | | | |
| 5 | Close Idle SQL Connections | | Closes every idle pooled connection of this TSDM process (Object Explorer and dialog connections). Query editor connections are never pooled and are not affected (documented connection-pooling behavior). |
| 6 | Clear Entra ID Token Cache | | Deletes cached Entra tokens; the next Entra connection signs in again. Disabled when no token is cached. |
| --- | | | |
| 7 | About TSDM... | | About box: grid `Component Name | Version` (TSDM, driver, parser, toolkit, operating system) and a `Copy Info` button that copies the grid (documented layout of the reference's About box). No vendor branding. |

Dropped: Send Feedback, Check for Updates, Roadmap, Check Service Status, Privacy (telemetry and
updater, out of scope).

`F1` with a T-SQL keyword selected in an editor opens the online T-SQL reference search for that
word in the default browser.

## 7. Behavior
1. A menu opens on click or `Alt+mnemonic`; arrow keys navigate; Enter activates; Esc closes one
   level.
2. Disabled items are shown grayed, never hidden, except the whole-menu visibility rules in
   section 4 and items explicitly marked hidden.
3. Check items show a check mark; radio groups show a bullet.
4. Shortcut text is right-aligned in the item and reflects the current key bindings.
5. A command invoked while disabled (via shortcut) does nothing and produces no error.
6. Recent Files entries that no longer exist show an error "The file `<path>` could not be found.
   Remove it from the list?" with Yes/No.

## 8. Keyboard shortcuts
Listed per item above. Complete table: SH-007.

## 9. SQL it runs
None.

## 10. Linux adaptation
- If the desktop exports a global menu (for example on some panels), the menu bar is exported to
  it; mnemonics still work.
- "Check for Updates" is omitted; updates come from the distribution's package manager.
- `Alt+Break`: see SH-007 for the extra Linux binding.

## 11. Acceptance criteria
- [ ] The menu bar shows File, Edit, View, Project, Tools, Window, Help with no query editor open, and inserts Query after View when a query editor is active. No Git or Extensions menu exists.
- [ ] Help shows View Help, Getting Started, Tips and Tricks, ---, Release Notes, ---, Close Idle SQL Connections, Clear Entra ID Token Cache, ---, About TSDM... in that order.
- [ ] Close Idle SQL Connections closes idle pooled connections and leaves every query editor connected.
- [ ] Tools shows Code Snippets Manager..., ---, Theme ▸, Editor Appearance ▸, Options....
- [ ] Every item in the tables above exists in the stated order with the stated separators.
- [ ] View menu shortcuts match: F8, F7, Ctrl+Alt+G, Ctrl+Alt+T, Ctrl+Alt+L, Ctrl+K Ctrl+W, Ctrl+\ Ctrl+E, Ctrl+Alt+O, Shift+Alt+Enter, Ctrl+-, Ctrl+Shift+-, F4, F5.
- [ ] Query ▸ Results is a radio group; exactly one entry is checked and it matches the SQL Editor toolbar state.
- [ ] File ▸ Save shows the active document's name ("Save SQLQuery1.sql").
- [ ] Window menu lists open documents and marks the active one.
- [ ] Reset Window Layout asks for confirmation and restores the default layout of SH-001.
- [ ] Items for unimplemented phase 2 features are present but disabled, not missing.
- [ ] Help ▸ About shows "TSDM" and no third-party product names.

## 12. Dependencies
SH-001, SH-006, SH-007, QE-001, QE-003, QE-005, DLG-010.

## 13. Sources
- https://learn.microsoft.com/ssms/tutorials/ssms-configuration (View, Tools, window menus; screenshots `viewmenu.png`, `tools.png`, `windowoptions.png`)
- https://learn.microsoft.com/ssms/f1-help/database-engine-query-editor-sql-server-management-studio (Query commands, context menu)
- https://learn.microsoft.com/ssms/sql-server-management-studio-keyboard-shortcuts
- https://learn.microsoft.com/ssms/menu-help/sql-server-management-studio-menu-help
- https://learn.microsoft.com/ssms/menu-help/save-as
- https://learn.microsoft.com/ssms/understand-sql-server-management-studio-windows-management
- https://learn.microsoft.com/ssms/customize-menus-and-shortcut-keys
- https://learn.microsoft.com/ssms/connection-pooling-sql-server-management-studio (Close Idle SQL Connections)
- https://learn.microsoft.com/ssms/scripting/format-t-sql (Edit ▸ Advanced ▸ Format SQL)
- https://learn.microsoft.com/ssms/presenter-mode (View ▸ Presenter Mode)
- https://learn.microsoft.com/ssms/menu-help/about-sql-server-management-studio
- https://learn.microsoft.com/ssms/quickstarts/work-with-query-results (Results submenu)
- Screenshots in `research/screenshots/`: `help menu option.png`, `git menu option.png`, `image_0005.png`, `color-theme-options.png`.
