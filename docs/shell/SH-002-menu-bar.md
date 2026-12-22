# SH-002 Menu bar

## 1. ID & name
`SH-002` Menu bar

## 2. Purpose
Defines every top-level menu, every item, its order, separators, submenus, shortcut and enabled
state. Other specs reference commands by the names used here.

## 3. Phase / Priority
Phase 1. Priority: must. Items marked `P2` are added with the phase 2 spec named in the row.

## 4. Layout
A single row directly under the title bar. Version 22 top-level menus as captured
(M-FILE-NC, M-FILE-QE):

```
no document active:   File  Edit  View  Git  Tools  Extensions  Window  Help   [Search ▾]
query editor active:  File  Edit  View  Query  Git  Project  Tools  Extensions  Window  Help   [Search ▾]
table designer active: File  Edit  View  Git  Project  Table Designer  Tools  Extensions  Window  Help
```

TSDM shows:

```
no document active:    File  Edit  View  Tools  Window  Help
query editor active:   File  Edit  View  Query  Tools  Window  Help
table designer active: File  Edit  View  Table Designer  Tools  Window  Help
```

- **Git** and **Extensions** are out of scope. The **Search** box follows the menus (SH-001).
- **Query** is visible only while a query editor is the active document. In the reference it is
  also hidden while the Options tab is active (M-FILE-QE, O-FRAME).
- **Project** appears in the reference only while a document is active and then holds a single
  item, `Project Properties` (M-PROJECT-QE). TSDM omits the Project menu until P2-005.
- **Table Designer** appears between Project and Tools while the Table Designer is active and
  Query is then hidden (T-DESIGNER). Its items are in DLG-008.
- Menus opened with the mouse show no underlined access keys in the reference; access keys are
  shown when the menu is opened from the keyboard. Mnemonics: `Alt+<first letter>` opens the menu.

## 5. Controls
Each menu item is a control of type *menu item* (or *check item*, *submenu*). The tables in
section 6 give label, shortcut, enabled condition and behavior. Most items carry a small
icon in the reference; TSDM uses its own icons (OE-003) where the reference shows one.

Toggle items (IntelliSense Enabled, Include Actual Execution Plan, Results to Grid, …) show
their "on" state as a frame drawn around the item's icon, not a check mark (M-QUERY-QE).
Radio-style lists without icons (Tools ▸ Editor Appearance) show a bullet; check lists without
icons (View ▸ Toolbars) show a check mark.

Evidence: every top-level menu and submenu below was captured from the running version 22.12
in two contexts, "not connected, no document" (`-NC`) and "connected, query editor active"
(`-QE`); see `docs/reference-captures/menus.md`.

## 6. Menus & context menus

`---` is a separator. "QE" means "a query editor is the active document". Rows marked
*(ref only)* exist in the reference and are omitted by TSDM; the reason is in
`out-of-scope.md` or noted.

### File (`&File`) — M-FILE-NC, M-FILE-QE
| # | Item | Shortcut | Enabled when | Behavior |
| --- | --- | --- | --- | --- |
| 1 | Connect Object Explorer... | | always | Opens DLG-001 targeting Object Explorer. |
| 2 | Disconnect Object Explorer | | an OE server node has focus | Disconnects that server node (OE-001). |
| --- | | | | |
| 3 | New ▸ | | always | Submenu below. |
| 4 | Open ▸ | | always | Submenu below. |
| — | Clone Repository... *(ref only)* | | | Git. |
| --- | | | | |
| 5 | Close | | a document is active | Closes the active document (save prompt, QE-001). The reference shows no shortcut here; the document tab menu shows `Ctrl+W` (C-TAB) and `Ctrl+F4` also works (SH-007). |
| 6 | Close Solution | | a solution is open | P2-005; disabled in phase 1. |
| --- | | | | |
| 7 | Save `<document name>` | Ctrl+S | active document is savable | Label carries the file name (`Save SQLQuery1.sql`); without a document it reads `Save` and is disabled. First save opens Save File As. |
| 8 | Save `<document name>` As... | | same | Save File As dialog (QE-001). Reads `Save As...` without a document. |
| 9 | Save All | Ctrl+Shift+S | always | Saves every modified document. |
| --- | | | | |
| — | View in Browser (Ctrl+Shift+W), Browse With... *(ref only)* | | | Built-in browser; shown disabled in the reference. |
| 10 | Page Setup... | | QE | Print page settings. |
| 11 | Print... | | QE or results focused | Prints editor text or the focused results pane. No shortcut is shown in the reference menu; Ctrl+P is bound (SH-007). |
| --- | | | | |
| 12 | Recent Files ▸ | | list not empty | Most recent paths first (default 10, Options ▸ Environment ▸ General); hidden while empty. The reference profile had no history, so the row's label and position are inferred from the documented setting. |
| --- | | | | |
| — | Account Settings... *(ref only)* | | | Cloud account manager. |
| --- | | | | |
| 13 | Exit | Alt+F4 | always | SH-001 closing flow. |

**File ▸ New** (M-FILE-NEW-NC)
| # | Item | Shortcut | Behavior |
| --- | --- | --- | --- |
| 1 | Project/Solution... | Ctrl+Shift+N | P2-005; disabled in phase 1. |
| — | Repository... *(ref only)* | | Git. |
| --- | | | |
| 2 | File... | Ctrl+Alt+N | New File dialog: `SQL Query` or `Text File`. |
| --- | | | |
| 3 | Query with Current Connection | Ctrl+N | New query editor using the active editor's connection, or the server selected in OE; if neither exists, opens DLG-001. |
| 4 | Database Engine Query | | Opens DLG-001, then a new editor on that connection. |
| — | Analysis Services DAX Query *(ref only)* | | Analysis Services. |
| — | Policy *(ref only)* | | Policy-Based Management. |

**File ▸ Open** (M-FILE-OPEN-NC)
| # | Item | Shortcut | Behavior |
| --- | --- | --- | --- |
| 1 | Project/Solution... | Ctrl+Shift+O | P2-005; disabled in phase 1. |
| 2 | Merge Extended Event Files... | | P2-014. Disabled until then. |
| — | Merge Audit Files... *(ref only)* | | Audit log viewer. |
| --- | | | |
| — | Folder... (Ctrl+Shift+Alt+O), Workspace... *(ref only)* | | Folder workspaces. |
| — | Analysis Services Database... *(ref only)* | | |
| --- | | | |
| 3 | File... | Ctrl+O | Open File dialog; `.sql` opens a query editor and prompts for a connection; `.sqlplan` opens a plan (P2-001); anything else opens as text. |
| --- | | | |
| 4 | File with New Connection... | | Open File dialog, then DLG-001 for the new editor. |
| 5 | File Disconnected... | | Open File dialog; the editor opens disconnected. |
| — | Policy *(ref only)* | | |

### Edit (`&Edit`) — M-EDIT-NC, M-EDIT-QE
| # | Item | Shortcut | Enabled when |
| --- | --- | --- | --- |
| 1 | Go To ▸ | | always |
| 2 | Find and Replace ▸ | | always (P2-006 for the *in Files* items) |
| --- | | | |
| 3 | Undo | Ctrl+Z | editor has undo history |
| 4 | Redo | Ctrl+Y | editor has redo history |
| — | Undo Last Global Action, Redo Last Global Action *(ref only)* | | |
| --- | | | |
| 5 | Cut | Ctrl+X | selection in an editable control |
| 6 | Copy | Ctrl+C | selection exists |
| 7 | Paste | Ctrl+V | clipboard has text and target editable |
| — | Show Clipboard History (Ctrl+Shift+V) *(ref only)* | | Windows clipboard history. |
| 8 | Duplicate | (none in TSDM) | text editor focused. The reference binds `Ctrl+D`, which also is Results to Grid in the Query menu; TSDM keeps `Ctrl+D` for Results to Grid (SH-007 §7 rule 6). |
| 9 | Delete | Del | selection or deletable node |
| --- | | | |
| 10 | Select All | Ctrl+A | text or grid focused |
| --- | | | |
| 11 | Insert File As Text... | | text editor focused (present only with an editor active) |
| 12 | Advanced ▸ | | text editor focused |
| 13 | Bookmarks ▸ | | text editor focused |
| 14 | Outlining ▸ | | text editor focused |
| 15 | IntelliSense ▸ | | QE |
| 16 | Multiple Carets ▸ | | text editor focused; `could` |

Without an editor the reference shows only rows 1–7, 9, 10 and Bookmarks (M-EDIT-NC); TSDM
keeps all rows and disables them instead (rule 2 in section 7).

**Edit ▸ Go To** (M-EDIT-GOTO-QE): Go To Line... (Ctrl+G; label `Go To...` with no editor),
Go To Next Issue in File (Alt+PgDn), Go To Previous Issue in File (Alt+PgUp), ---,
Go To Last Edit Location (Ctrl+Shift+Backspace). The reference's solution-wide items (Go To
Text, All, File, Recent File, Type, Member, Symbol) are *(ref only)*.

**Edit ▸ Find and Replace** (M-EDIT-FIND-NC): Quick Find (Ctrl+F), Quick Replace (Ctrl+H),
Find in Files (no default binding: Ctrl+Shift+F is Results to File), Replace in Files
(Ctrl+Shift+H).

**Edit ▸ Advanced** (M-EDIT-ADVANCED-QE; no separators in the reference)
| Item | Shortcut |
| --- | --- |
| Format SQL | Ctrl+K, Ctrl+Q (P2-018) |
| Tabify Selected Lines | |
| Untabify Selected Lines | |
| Make Uppercase | Ctrl+Shift+U |
| Make Lowercase | Ctrl+Shift+L |
| Move Selected Lines Up | Alt+Up |
| Move Selected Lines Down | Alt+Down |
| Delete Horizontal White Space | Ctrl+K, Ctrl+\ |
| Expand Selection | Shift+Alt+= |
| View White Space | Ctrl+R, Ctrl+W |
| Word Wrap | Ctrl+E, Ctrl+W |
| Incremental Search | Ctrl+I |
| Toggle Line Comment | Ctrl+/ |
| Toggle Block Comment | Ctrl+Shift+/ |
| Sort Lines | Shift+Alt+L, Shift+Alt+S |
| Join Lines | Shift+Alt+L, Shift+Alt+J |
| Next subword | Ctrl+Alt+Right |
| Previous subword | Ctrl+Alt+Left |
| Expand Selection to Line | Shift+Alt+E |
| Comment Selection | Ctrl+K, Ctrl+C |
| Uncomment Selection | Ctrl+K, Ctrl+U |
| Increase Line Indent | |
| Decrease Line Indent | |
| Set End of Line Sequence ▸ | CRLF / LF (QE-001) |
| Set Indentation ▸ | Tabs / Spaces |
| Set Encoding ▸ | UTF-8 with signature, UTF-8 without signature, UTF-16 LE, UTF-16 BE, Western European (Windows 1252) (QE-001) |

The three file-format submenus are radio groups that mark the active document's choice, matching
the margin bar (QE-002 §4.1); a mixed or CR-only file leaves Set End of Line Sequence unmarked.
Set End of Line Sequence and Set Encoding change the format written on the next save and mark the
document modified, like Advanced Save Options (QE-001 §7), which keeps the full code-page list.
Set Indentation converts the leading whitespace of every line to tabs or spaces at the current tab
size as one undo step and makes Tab and new indents use that choice for the document until it
closes, overriding the Tabs option †.

Shortcuts with punctuation keys are given for a US layout; the capture machine's ABNT2 layout
displayed `Ctrl+]` and `Ctrl+;` for the same physical keys.

**Edit ▸ Bookmarks** (M-EDIT-BOOKMARKS-QE): Toggle Bookmark (Ctrl+K, Ctrl+K), Enable All
Bookmarks, Enable Bookmark, Previous Bookmark (Ctrl+K, Ctrl+P), Next Bookmark (Ctrl+K, Ctrl+N),
Clear Bookmarks (Ctrl+K, Ctrl+L), ---, Previous Bookmark In Document, Next Bookmark In Document,
Clear All Bookmarks In Document. The folder rows and Add Task List Shortcut are *(ref only)*.

**Edit ▸ Outlining** (M-EDIT-OUTLINING-QE): Toggle Outlining Expansion (Ctrl+M, Ctrl+M),
Toggle All Outlining (Ctrl+M, Ctrl+L), Stop Outlining (Ctrl+M, Ctrl+P), Stop Hiding Current
(Ctrl+M, Ctrl+U). Start Automatic Outlining resumes region detection after Stop Outlining.

**Edit ▸ IntelliSense** (M-EDIT-INTELLISENSE-QE)
| Item | Shortcut |
| --- | --- |
| List Members | Ctrl+J |
| Parameter Info | Ctrl+Shift+Space |
| Quick Info | Ctrl+K, Ctrl+I |
| Complete Word | Ctrl+Space |
| Switch between automatic and tab-only IntelliSense completion | Ctrl+Alt+Space |
| Refresh Local Cache | Ctrl+Shift+R |
| --- | |
| Surround With... | Ctrl+K, Ctrl+S (P2-007) |
| Insert Snippet... | Ctrl+K, Ctrl+X (P2-007) |

**Edit ▸ Multiple Carets** (M-EDIT-CARETS-QE; `could`): Insert Next Matching Caret
(Shift+Alt+.), Insert Carets at All Matching (Shift+Alt+;), Remove Last Caret (Shift+Alt+,),
Move Last Caret Down (Shift+Alt+/), Rotate Primary Caret Down, Rotate Primary Caret Up.

### View (`&View`) — M-VIEW-NC, M-VIEW-QE
| # | Item | Shortcut | Behavior |
| --- | --- | --- | --- |
| — | Open, Open With... *(ref only)* | | Shown only with an editor active; solution items. |
| 1 | Object Explorer | F8 | Shows and focuses OE (OE-001). |
| 2 | Object Explorer Details | F7 | Opens/focuses OED (OE-008). |
| 3 | Registered Servers | Ctrl+Alt+G | P2-004. |
| 4 | Template Explorer | Ctrl+Alt+T | P2-003. |
| --- | | | |
| 5 | Solution Explorer | Ctrl+Alt+L | P2-005. |
| — | Git Changes, Git Repository, Team Explorer, GitHub Copilot Chat *(ref only)* | | |
| --- | | | |
| 6 | Bookmarks | Ctrl+K, Ctrl+W | Bookmark list window; `could`. |
| --- | | | |
| 7 | Error List | Ctrl+\, Ctrl+E | IntelliSense error list (QE-004). The reference displays `Ctrl+\, E`. |
| 8 | Output | Ctrl+Alt+O | Output window (text log with channel selector). |
| — | Notifications, Terminal *(ref only)* | | |
| — | Other Windows ▸ *(ref only)* | | Holds only Package Manager Console, C# Interactive, Code Metrics. |
| --- | | | |
| 9 | Presenter Mode ▸ | | Toggle Presenter Mode (Ctrl+Shift+F5), Edit Presenter Mode Settings, Restore Default Font Settings; `could`, SH-001. |
| 10 | Toolbars ▸ | | Check list (M-VIEW-TOOLBARS-NC). TSDM lists SQL Editor (checked), Standard (checked), Table Designer, Text Editor. The reference's Customize... row is *(ref only)*. |
| 11 | Full Screen | Shift+Alt+Enter | Toggle. |
| — | All Windows (Shift+Alt+M) *(ref only)* | | |
| --- | | | |
| 12 | Navigate Backward | Ctrl+- | Previous caret location. |
| 13 | Navigate Forward | Ctrl+Shift+- | Next location. |
| --- | | | |
| 14 | Properties Window | F4 | SH-008. |
| --- | | | |
| 15 | Refresh | F5 | Refreshes the focused tool window node. Hidden (not merely disabled) while a text editor has focus, where F5 executes (M-VIEW-QE). |

There is no Find Results entry in version 22; Find Results opens from Find in Files (P2-006).

### Query (`&Query`) — only with QE active (M-QUERY-QE)
| # | Item | Shortcut | Type | Behavior |
| --- | --- | --- | --- | --- |
| 1 | Connection ▸ | | submenu | Connect..., Disconnect, Disconnect All Queries, Change Connection... (QE-005; M-QUERY-CONNECTION-QE). |
| --- | | | | |
| 2 | Open Server in Object Explorer | Alt+F8 | item | Connects OE to the editor's server and selects its database. |
| 3 | Specify Values for Template Parameters... | Ctrl+Shift+M | item | P2-003. |
| --- | | | | |
| 4 | Execute | F5 | item | QE-003. The reference menu displays `Alt+X`; F5, Ctrl+E and Alt+X all execute (SH-007). |
| 5 | Cancel Executing Query | Alt+Break | item | QE-003. Enabled only while executing. |
| 6 | Parse | Ctrl+F5 | item | QE-003. |
| 7 | Display Estimated Execution Plan | Ctrl+L | item | P2-001. |
| 8 | IntelliSense Enabled | Ctrl+B, Ctrl+I | toggle | QE-004. |
| --- | | | | |
| — | Trace Query in SQL Server Profiler (Ctrl+Alt+P), Analyze Query in Database Engine Tuning Advisor *(ref only)* | | | Windows tools. |
| --- | | | | |
| — | Design Query in Editor... (Ctrl+Shift+Q) *(ref only)* | | | Query Designer. |
| --- | | | | |
| 9 | Include Actual Execution Plan | Ctrl+M | toggle | P2-001. |
| 10 | Include Live Query Statistics | | toggle | P2-001 (`could`). |
| 11 | Include Client Statistics | Shift+Alt+S | toggle | QE-006. |
| 12 | Reset Client Statistics | | item | QE-006: clears the trial history. |
| --- | | | | |
| 13 | SQLCMD Mode | | toggle | P2-008. |
| --- | | | | |
| 14 | Results To ▸ | | submenu | Results to Text (Ctrl+T), Results to Grid (Ctrl+D), Results to File (Ctrl+Shift+F), in that order; radio group shown by icon frames (M-QUERY-RESULTSTO-QE). |
| --- | | | | |
| 15 | Query Options... | | item | QE-008. |

### Tools (`&Tools`) — M-TOOLS-NC
Reference, complete: Manage Preview Features · --- · Query Hint Recommendation Tool · --- ·
Create Project from Database... · --- · SQL Server Profiler · Database Engine Tuning Advisor ·
Azure-SSIS Integration Runtime ▸ · --- · Schema Compare · --- · Code Snippets Manager...
(Ctrl+K, Ctrl+B) · --- · NuGet Package Manager ▸ · --- · External Tools... · --- · Theme ▸ ·
Editor Appearance ▸ · Import and Export Settings... · Customize... · Options...

TSDM keeps:

| # | Item | Shortcut | Behavior |
| --- | --- | --- | --- |
| 1 | Code Snippets Manager... | Ctrl+K, Ctrl+B | P2-007. |
| --- | | | |
| 2 | Theme ▸ | | Light, Dark, eleven TSDM color themes (Amethyst, Apricot, Citrine, Ember, Evergreen, Glacier, Graphite, Harbor, Linen, Midnight, Petal), Use system setting; no separator; swatch per named row, current one framed, or a bullet (●) on Use system setting when it is current (SH-001 §7 Themes, which maps each to the reference row in M-TOOLS-THEME-NC). Light, Dark and Use system setting are S-28; the color themes are S-36. |
| 3 | Editor Appearance ▸ | | Match Theme (default), Light, Dark, Light Extra Contrast, Dark Extra Contrast (radio; M-TOOLS-EDITORAPP-NC). Extra Contrast rows use the editor-only palettes of SH-001 §7 Themes (S-28). `could`. |
| 4 | Options... | | DLG-010. |

### Window (`&Window`) — M-WINDOW-NC, M-WINDOW-QE
| # | Item | Shortcut | Enabled when | Behavior |
| --- | --- | --- | --- | --- |
| 1 | Next Pane | F6 | QE with visible results or a split editor | Cycles focus through the editor pane(s) and visible results. |
| 2 | Previous Pane | Shift+F6 | same | Reverse. |
| 3 | Show Results Pane | Ctrl+R | QE | Toggles the results pane (QE-006). |
| --- | | | | |
| 4 | Split Tab | | text editor active | Splits the editor into two panes; toggles. |
| --- | | | | |
| 5 | Dock | | active tool window is floating | SH-006. |
| 6 | Dock in Tab Group | | active is a tool window | SH-006. |
| 7 | Auto Hide | | active is a docked tool window | SH-006. |
| 8 | Move To New Window | | a window is active | Floats it (SH-006). |
| --- | | | | |
| 9 | Pin Tab | | a document is active | SH-006. |
| --- | | | | |
| 10 | Save Window Layout | | always | Saves the current docking and toolbar arrangement under a name (SH-006). |
| 11 | Apply Window Layout ▸ | | always | Saved layouts; disabled row `No Saved Layouts` when none. |
| 12 | Manage Window Layouts | | always | Renames, deletes, and reorders saved layouts (SH-006). |
| 13 | Reset Window Layout | | always | Confirmation, then the default layout of SH-001. |
| --- | | | | |
| 14 | Auto Hide All | | any docked tool window | SH-006. |
| 15 | Close All Tabs | | any document | Save prompt, then closes all. |
| 16 | Restore Closed Tab | Ctrl+K, Ctrl+Z | a document tab was closed this session | Reopens the last closed document tab (SH-006). |
| --- | | | | |
| 17 | Reset Current Object Explorer Details View | | OED active | Restores OE-008 default columns. |
| --- | | | | |
| 18 | `1 <title>` … `9 <title>` | | documents open | Bullet on the active one; long titles elided in the middle (`SQLQuery1.sql - DESKTOP-9OIG...DESKTOP-9OIGKR1\VMUser (56))`). Count from Options (default 10). |
| 19 | Windows... | | always | Dialog listing all documents with Activate, Save, Close Window(s). |

There are no Float, New Window, New Horizontal/Vertical Tab Group items in version 22.

### Help (`&Help`) — M-HELP-NC
Reference: View Help (Ctrl+F1) · Getting Started · Tips and Tricks · What's New? · --- ·
Send Feedback ▸ · --- · Check for Updates · Release Notes · Roadmap · --- · Check Service
Status · Privacy ▸ · --- · Close Idle SQL Connections · Clear Entra ID Token Cache · --- ·
About... TSDM keeps:

| # | Item | Shortcut | Behavior |
| --- | --- | --- | --- |
| 1 | View Help | Ctrl+F1 | Opens TSDM documentation in the default browser. |
| 2 | Getting Started | | Opens the getting-started page of TSDM's documentation. |
| 3 | Tips and Tricks | | Opens the tips page of TSDM's documentation. |
| --- | | | |
| 4 | Release Notes | | Opens TSDM's release notes. |
| --- | | | |
| 5 | Close Idle SQL Connections | | Closes every idle pooled connection of this TSDM process. Query editor connections are never pooled and are not affected. |
| 6 | Clear Entra ID Token Cache | | Deletes cached Entra tokens. The reference keeps it enabled even with no cached token. |
| --- | | | |
| 7 | About TSDM... | | About box (D-ABOUT): product name, version, grid `Component Name | Version` with the TSDM version (one row; TSDM's own projects share it, taken from the `vX.Y.Z` release tag), SQL client driver version, .NET runtime, operating system, and kernel release, caption `To copy component name and version information, click Copy Info.`, the license line `TSDM is licensed under the Apache License, Version 2.0.`, buttons `View License`, `Copy Info`, `OK`. `View License` opens the `TSDM License` window: the full license text, read-only and monospaced, from the copy of the repository `LICENSE` embedded in the app (works offline, no extra files in any package), and `Close` (Esc). The reference shows a copyright notice instead (S-40). No vendor branding. |

Dropped: What's New?, Send Feedback, Check for Updates, Roadmap, Check Service Status, Privacy.

`F1` with a T-SQL keyword selected in an editor opens the online T-SQL reference search for that
word in the default browser.

## 7. Behavior
1. A menu opens on click or `Alt+mnemonic`; arrow keys navigate; Enter activates; Esc closes one
   level.
2. Disabled items are shown grayed, never hidden, except the whole-menu visibility rules in
   section 4 and rows the tables mark as hidden (View ▸ Refresh in an editor, Recent Files while
   empty).
3. Toggle items with an icon show the on state as a frame around the icon; list toggles without
   icons show a check mark (Toolbars) or a bullet (Editor Appearance, Window document list).
4. Shortcut text is right-aligned in the item and reflects the current key bindings.
5. A command invoked while disabled (via shortcut) does nothing and produces no error.
6. Recent Files entries that no longer exist show an error "The file `<path>` could not be found.
   Remove it from the list?" with Yes/No. Yes removes only that entry. No and dismissing the
   prompt keep the entry.
7. Successfully opening or saving a local query or text document moves the path used for that
   operation to the top of Recent Files. Entries are deduplicated by canonical path. Reopening
   uses the stored path so the selected filename still determines the editor type (QE-001 §7).
   Opening an already open file activates its tab and also moves the entry to the top. History
   survives restart and retains up to 24 paths, the largest display limit.

## 8. Keyboard shortcuts
Listed per item above. Complete table: SH-007.

## 9. SQL it runs
None.

## 10. Linux adaptation
- If the desktop exports a global menu (for example on some panels), the menu bar is exported to
  it; mnemonics still work.
- There is no Help ▸ Check for Updates item (OQ-049). Distribution and Flatpak packages get
  updates from their package manager and never check. The AppImage and the Windows portable zip
  have no package manager, so they check once per launch, about 5 seconds after the main window
  appears, through the GitHub Releases API, and show a non-modal notice when a newer stable
  release exists (S-38; SH-005 §7 rule 7). The setting `Check for updates on startup` (DLG-010,
  Environment ▸ General) turns this off. Packages built without a release tag skip the request
  when the running version is the MinVer fallback (`0.0.0-dev.0`, optionally with a commit count).
  The reason is written only to the `-log` activity log. TSDM never downloads or installs anything itself.
- `Alt+Break`: see SH-007 for the extra Linux binding.

## 11. Acceptance criteria
- [ ] With no document active the menu bar shows File, Edit, View, Tools, Window, Help; with a query editor active it shows File, Edit, View, Query, Tools, Window, Help; with the Table Designer active, Table Designer replaces Query. No Git, Extensions or Project menu exists.
- [ ] File shows Connect Object Explorer..., Disconnect Object Explorer, ---, New, Open, ---, Close, Close Solution, ---, Save `<doc>`, Save `<doc>` As..., Save All, ---, Page Setup..., Print..., ---, Exit, with Recent Files inserted only when the list is not empty.
- [ ] Query ▸ Results To lists Results to Text, Results to Grid, Results to File in that order; exactly one is marked and it matches the SQL Editor toolbar state.
- [ ] View ▸ Refresh is absent while a text editor has focus and present (F5) otherwise.
- [ ] Window shows Next Pane, Previous Pane and Show Results Pane at the top when a query editor is active, and lists open documents with the active one marked.
- [ ] Help shows View Help, Getting Started, Tips and Tricks, ---, Release Notes, ---, Close Idle SQL Connections, Clear Entra ID Token Cache, ---, About TSDM... in that order.
- [ ] Close Idle SQL Connections closes idle pooled connections and leaves every query editor connected.
- [ ] Tools shows Code Snippets Manager..., ---, Theme, Editor Appearance, Options....
- [ ] File ▸ Save shows the active document's name ("Save SQLQuery1.sql") and reads "Save" (disabled) with no document.
- [ ] Reset Window Layout asks for confirmation and restores the default layout of SH-001.
- [ ] Items for unimplemented phase 2 features are present but disabled, not missing.
- [ ] Help ▸ About shows "TSDM" and no third-party product names.
- [ ] Help ▸ About states the Apache-2.0 license; View License opens the full text of the repository LICENSE without network access, and Close or Esc dismisses it.

## 12. Dependencies
SH-001, SH-006, SH-007, QE-001, QE-003, QE-005, DLG-008, DLG-010.

## 13. Sources
- Reference captures (version 22.12, 2026-11-16): `docs/reference-captures/menus.md` — M-FILE-NC, M-FILE-NEW-NC, M-FILE-OPEN-NC, M-FILE-QE, M-EDIT-NC, M-EDIT-QE, M-EDIT-GOTO-QE, M-EDIT-FIND-NC, M-EDIT-ADVANCED-QE, M-EDIT-BOOKMARKS-QE, M-EDIT-OUTLINING-QE, M-EDIT-INTELLISENSE-QE, M-EDIT-CARETS-QE, M-VIEW-NC, M-VIEW-QE, M-VIEW-TOOLBARS-NC, M-VIEW-PRESENTER-NC, M-QUERY-QE, M-QUERY-CONNECTION-QE, M-QUERY-RESULTSTO-QE, M-PROJECT-QE, M-TOOLS-NC, M-TOOLS-THEME-NC, M-TOOLS-EDITORAPP-NC, M-WINDOW-NC, M-WINDOW-QE, M-WINDOW-APPLY-NC, M-HELP-NC; `dialogs.md` D-ABOUT; `table-designer.md` T-DESIGNER.
- https://learn.microsoft.com/ssms/tutorials/ssms-configuration (View, Tools, window menus)
- https://learn.microsoft.com/ssms/f1-help/database-engine-query-editor-sql-server-management-studio (Query commands, context menu)
- https://learn.microsoft.com/ssms/sql-server-management-studio-keyboard-shortcuts
- https://learn.microsoft.com/ssms/menu-help/sql-server-management-studio-menu-help
- https://learn.microsoft.com/ssms/connection-pooling-sql-server-management-studio (Close Idle SQL Connections)
- https://learn.microsoft.com/ssms/scripting/format-t-sql (Edit ▸ Advanced ▸ Format SQL)
- https://learn.microsoft.com/ssms/presenter-mode (View ▸ Presenter Mode)
- https://learn.microsoft.com/ssms/menu-help/about-sql-server-management-studio
