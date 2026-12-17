# QE-001 Query editor window and tabs

## 1. ID & name
`QE-001` Query editor window and tabs

## 2. Purpose
The document window for writing and running T-SQL: its internal layout, tab title, file handling
(new, open, save, encoding), close prompts, and the editor context menu.

## 3. Phase / Priority
Phase 1. Priority: must.

## 4. Layout
```
| SQLQuery1.sql - srv01.Sales (sa (57))*  📌 X |                                    tab
+---------------------------------------------------------------------------+
| ▌ 1  -- Select rows from table 'Customers'                              |÷|  editor pane
| ▌ 2  SELECT * FROM dbo.Customers                                        | |  (÷ = split handle)
|   3                                                                     | |
+---------------------------------------------------------------------------+
| [100 % ▾] ✔ No issues found  ↑ ↓ ◀━━━━━━━━━━━━━━▶   Ln: 2  Ch: 1  TABS  LF  UTF-8 |  margin bar (QE-002 §4.1)
+═══════════════════════════ splitter ══════════════════════════════════════+
| ▦ Results | 🗎 Messages |                                                 |  results pane (QE-006)
| ...                                                                       |
+---------------------------------------------------------------------------+
| ✔ Query executed successfully. | srv01 (16.0 RTM) | sa (57) | Sales | 00:00:00 | 4 rows |  QE-007
+---------------------------------------------------------------------------+
```

- Editor pane on top, results pane below, editor status bar at the bottom; taken from the
  reference screenshot.
- The results pane starts hidden. Execute, Parse or Show Results Pane can reveal it.
- Default split after first execution: editor ≈ 45 %, results ≈ 55 % of the document height
  (G-Q1-RESULT-LEFT: editor 340 px, results 390 px).
- Left margin, from left: indicator margin (bookmarks), line numbers (on by default, option),
  change-tracking bar (yellow = edited and unsaved, green = edited and saved; the screenshot
  shows the yellow bar), outlining margin.
- The editor's margin bar (zoom, issue count, caret position, tabs/spaces, line endings,
  encoding) is specified in QE-002 §4.1.

### Tab title
Version 22 screenshots show `SQLQuery...(sa (52))*`, `getlocks.s... (sa (52))`,
`SQLQuery2....ator (54))`, `bob.sql - (l...y.Brown (71))` and, for a renamed unsaved tab,
`AW_Top5_Cust...ventureWorks*`.

Format: `<file name> - <server>.<database> (<login> (<spid>))`, followed by `*` when modified.
When the title is longer than the tab, the middle is replaced by `...` (the screenshots show
elision inside the file name and inside the connection part).

| State | Title |
| --- | --- |
| New, connected | `SQLQuery1.sql - srv01.Sales (sa (57))` |
| Modified | `SQLQuery1.sql - srv01.Sales (sa (57))*` |
| Disconnected | `SQLQuery1.sql - not connected` |
| Executing | `SQLQuery1.sql - Executing...*`: the connection part is replaced by `Executing...` (G-Q3-EXECUTING shows `SQLQuery1.s...Executing...*`) |
| Saved file | `orders.sql - srv01.Sales (sa (57))` |
| Renamed (unsaved) | `<custom name> - srv01.Sales (sa (57))` |

- New editors are numbered `SQLQuery<n>.sql`, n starting at 1 per application session and never
  reused in that session.
- Tooltip for a saved file is its full path; for an unsaved one the full title.
- Which parts appear is configurable (DLG-010 ▸ Text Editor ▸ Editor Tab and Status Bar): include
  database name, file name, login name, server name (all true by default). Elision: the middle of
  the whole title is replaced by `...` so the tab fits Environment ▸ Tabs ▸ `Maximum tab width`
  (215 px; minimum 60 px), for example `SQLQuery1.s...MUser (56))` (SHELL-QE-OPEN, SH-006).

### Rename tab (documented, version 22)
Tab context menu ▸ `Rename Tab` on an **unsaved** `.sql` tab opens a small dialog (text box, OK,
Cancel). The name may not contain `\ / : * ? " < >`; OK is disabled while it does. The custom
name replaces the file-name part of the title and can be changed again while the tab is unsaved.
On first save the custom name pre-fills **File name** in Save File As; after saving, the tab shows
the file name and Rename Tab is no longer available (use Save As to rename). Executing a query
keeps the custom name (22.8 fix).

## 5. Controls

| Control | Type | Label | Default | Enabled when | Behavior |
| --- | --- | --- | --- | --- | --- |
| Text editor | code editor | — | empty | always (also while executing) | QE-002. |
| Split handle | drag handle above the vertical scrollbar | tooltip `Split` † | unsplit | always | Drag down to split the editor pane into two synchronized views of the same text; drag to the top to remove. |
| Margin bar | status strip | QE-002 §4.1 | visible | always | Zoom, issues, caret, whitespace, line endings, encoding. |
| Splitter | horizontal drag bar | — | — | results pane visible | Double-click toggles between last position and 50/50 †. |
| Results pane | tab control | QE-006 | hidden | after a run starts or when shown manually | Ctrl+R shows/hides. |
| Editor status bar | status strip | QE-007 | visible | — | |

## 6. Menus & context menus

### Editor context menu (order and shortcuts from C-EDITOR)
| # | Item | Shortcut | In TSDM |
| --- | --- | --- | --- |
| 1 | Cut | Ctrl+X | ✓ |
| 2 | Copy | Ctrl+C | ✓ |
| 3 | Paste | Ctrl+V | ✓ |
| --- | | | |
| 4 | Format SQL | Ctrl+K, Ctrl+Q | P2-018 (version 22.7+; C-EDITOR places it above Insert Snippet after the out-of-scope AI items) |
| --- | | | |
| 5 | Insert Snippet... | Ctrl+K, Ctrl+X | P2-007 (disabled before) |
| 6 | Surround With... | Ctrl+K, Ctrl+S | P2-007 (disabled before) |
| --- | | | |
| 7 | Connection ▸ | | ✓ Connect..., Disconnect, Disconnect All Queries, Change Connection... (M-QUERY-CONNECTION-QE) |
| 8 | Open Server in Object Explorer | Alt+F8 | ✓ |
| --- | | | |
| 9 | Execute | F5 | ✓ (C-EDITOR displays `Alt+X`; F5, Ctrl+E and Alt+X all execute per SH-007) |
| 10 | Display Estimated Execution Plan | Ctrl+L | P2-001 |
| 11 | IntelliSense Enabled | Ctrl+B, Ctrl+I | ✓ (toggle) |
| — | Trace Query in SQL Server Profiler | Ctrl+Alt+P | dropped |
| — | Analyze Query in Database Engine Tuning Advisor | | dropped |
| — | Design Query in Editor... | Ctrl+Shift+Q | dropped |
| --- | | | |
| 12 | Include Actual Execution Plan | Ctrl+M | P2-001 (toggle) |
| 13 | Include Live Query Statistics | | P2-001 (toggle) |
| 14 | Include Client Statistics | Shift+Alt+S | ✓ (toggle) |
| --- | | | |
| 15 | Results To ▸ | | ✓ Results to Text (Ctrl+T), Results to Grid (Ctrl+D), Results to File (Ctrl+Shift+F) (M-QUERY-RESULTSTO-QE, QE-006 §6) |
| --- | | | |
| 16 | Properties Window | F4 | ✓ |
| --- | | | |
| 17 | Query Options... | | ✓ |

### Tab context menu
SH-006 §6.

## 7. Behavior

Discard all incoming results, messages and status updates for an execution as soon as it is canceled or superseded, or its tab closes. This includes callbacks already queued for display.

### Creating
1. New Query (Ctrl+N, toolbar, OE node ▸ New Query): creates `SQLQuery<n>.sql`, connected per
   SH-003 control 7, caret at line 1. The document is empty and unmodified.
2. The source lists these ways to open an editor: toolbar New Query, File ▸ New ▸ Database
   Engine Query, OE server or database ▸ New Query, opening a file, and commands that generate a
   script into a new window (Script As, Select Top, Modify, templates).

### Opening files
1. File ▸ Open ▸ File (Ctrl+O), drag a file onto the window, command line, Recent Files.
2. `.sql` → query editor. Connection: reuse the active editor's or OE-selected server's
   connection parameters to open a new connection; if none, show DLG-001; if that is canceled,
   the file opens **disconnected** †.
3. Encoding detection order: BOM (UTF-8, UTF-16 LE/BE) → valid UTF-8 → fallback encoding from
   options (default Windows-1252 †). The detected encoding and line-ending style are remembered
   and reused on save.
4. A file already open is activated rather than opened twice.
5. Files over 10 MB open with a warning that IntelliSense and outlining are off †.
6. If the file changes on disk while open (and DLG-010 "Detect when file is changed outside the
   environment" is on): on next activation, a document without unsaved changes reloads silently
   while "Reload modified files unless there are unsaved changes" is on; otherwise prompt "This
   file has been modified outside of the source editor. Do you want to reload it?" Yes / Yes to
   All / No / No to All †.
7. File ▸ Open starts in the active document's folder when "Open file using directory of
   currently active document" is on (otherwise the last folder used).
8. When "Check for consistent line endings on load" is on and the file mixes line endings, a
   prompt **Inconsistent Line Endings** † shows the path, a `Line endings:` drop-down (Windows
   (CR LF), Macintosh (CR), Unix (LF); preselected to the first ending found) and Yes / No. Yes
   converts the text and leaves the document modified; No keeps the file as it is.
9. A read-only file (the user lacks write permission) opens editable while "Allow editing of
   read-only files; warn when attempting to save" is on, and read-only otherwise.

### Saving
1. Ctrl+S on an unsaved document opens **Save File As**: native file chooser, default name = tab
   file name, default folder = last used (initially `~/Documents/TSDM` †), type filter
   `SQL Files (*.sql)`, `All Files (*)`.
2. **File ▸ Advanced Save Options...** (visible while a text or query editor is active; the
   reference reaches it through a drop-down on Save, "Save with Encoding") opens **Advanced Save
   Options**:

   ```
   +-- Advanced Save Options --------------------------- [X] +
   | Encoding:     [Unicode (UTF-8 with signature)        ▾] |
   | Line endings: [Current Setting                       ▾] |
   |                                       [ OK ] [ Cancel ] |
   +---------------------------------------------------------+
   ```
   Encoding list: UTF-8 with signature, UTF-8 without signature, UTF-16 LE, UTF-16 BE, Western
   European (Windows-1252) and the other single-byte code pages the runtime provides. Line
   endings: `Current Setting`, `Windows (CR LF)`, `Macintosh (CR)`, `Unix (LF)` (the three
   documented choices plus "keep"). Confirming updates the document's encoding and line endings
   and marks it modified so the next Save writes the new format.
3. Defaults for new files: UTF-8 with signature †, line endings per Linux adaptation.
4. Save failure (permissions, disk full): error box with the OS message; the document stays
   modified.
5. Saving does not touch the connection or the results.
6. DLG-010 Environment ▸ Documents on save †: saving over a read-only file shows **Save of
   Read-Only File** with Save As... / Overwrite (adds the owner's write permission) / Cancel.
   "Save files with a specific encoding" writes every saved file in the chosen `Save encoding`.
   When the text has characters the target encoding cannot hold, the file is saved as Unicode
   (UTF-8 with signature) if "Save documents as Unicode when data cannot be saved in codepage" is
   on; otherwise a **Save as Unicode** prompt offers Yes (Unicode) / No (save anyway, characters
   replaced) / Cancel.

### AutoRecover

When Environment ▸ AutoRecover is enabled, TSDM periodically backs up modified SQL query tabs
to the application's XDG state directory. After an interrupted session, the next launch opens
backups within the configured lifetime as modified, disconnected query tabs. Save As writes the
recovered text to a path the user chooses. Saving or discarding a tab removes its backup.

### Closing
1. Unmodified → closes immediately (after the transaction check below).
2. Modified → modal prompt (MSG-CLOSE-MODIFIED): no title text, heading `Save changes to the
   following items?`, a list box with one line per document (`SQLQuery1.sql*`; a designer shows
   `DESKTOP-9OIGKR1.TSDM_Capture - dbo.Customer*`), and buttons **Save** (default, accent),
   **Don't Save**, **Cancel**. Cancel returns to the document unchanged. Option "Prompt to save unsaved T-SQL
   query windows on close" (default on; documented) turns this off for never-saved query
   windows.
3. Open transaction check (documented option "Check for open transactions before closing T-SQL
   query windows", default on): if the session's `@@TRANCOUNT > 0`, prompt "There are
   uncommitted transactions. Do you wish to commit these transactions before closing the
   window?" Yes (COMMIT) / No (ROLLBACK by disconnect) / Cancel. `UNSPECIFIED (OQ-036)` wording.
4. Closing while executing: prompt "The query is currently executing. Do you want to cancel the
   query?" Yes cancels then closes; No keeps the tab †.
5. Closing the tab closes the editor's connection.

### Split view
Both panes show the same buffer with independent scroll and caret; F6 cycles editor pane(s) and
results.

### Printing
Ctrl+P prints the editor text when the editor has focus, or the active results tab when the
results pane has focus (documented). Uses the Printer font settings. The Print dialog includes
an unchecked `Include line numbers` option for editor text. On Linux, the dialog lists CUPS
queues when the CUPS client tools are available and also offers Save as PDF. Page Setup
controls paper size, orientation and margins for the current window.

## 8. Keyboard shortcuts
Ctrl+N, Ctrl+O, Ctrl+S, Ctrl+Shift+S, Ctrl+F4, Ctrl+P, Ctrl+R (toggle results pane), F6 /
Shift+F6 (cycle panes), Shift+Alt+Enter (full screen), Ctrl+wheel (zoom), F4.

## 9. SQL it runs
- On connect: session setup from QE-008 (`SET` options), then the facts batch of DLG-001 §9.
- On close with the transaction check: `SELECT @@TRANCOUNT;` then optionally `COMMIT TRANSACTION`
  repeated until zero.

## 10. Linux adaptation
- **Line endings and encoding.** Existing files keep their style and encoding (shown in the
  margin bar). New files default to UTF-8 with signature (readable by the reference app) and
  `Unix (LF)` line endings; the options "Default encoding for new files" and "Default line
  endings for new files" in DLG-010 offer CR LF for teams sharing with Windows users.
- **Paths** are case-sensitive; "already open" detection compares canonical paths (symlinks
  resolved).
- **File chooser** is the toolkit/portal dialog, which cannot host a custom split Save or
  Encoding button; TSDM exposes **File ▸ Advanced Save Options...** while a text or query editor
  is active (and clicking the margin bar's Encoding cell in QE-002 opens the same dialog).
- File-change detection uses inotify with a fallback to checking the modification time on
  activation.

## 11. Acceptance criteria
- [ ] Close a running tab, open another, then deliver the old rows, messages and final status. The closed tab stays closed and the new tab retains its own output and status.
- [ ] Ctrl+N with a connected server opens a tab titled `SQLQuery<n>.sql - <server>.<db> (<login> (<spid>))`.
- [ ] Typing adds `*` to the title; saving removes it and replaces the file-name part with the saved name.
- [ ] The second new query in a session is `SQLQuery2.sql` even if the first was closed.
- [ ] The results pane starts hidden, opens on execution and toggles with Ctrl+R.
- [ ] The right-click menu shows the items of the table in order, with the dropped items absent.
- [ ] Rename Tab on an unsaved tab changes its title; a name containing `?` is rejected; saving pre-fills the file name with the custom name and removes Rename Tab from the menu.
- [ ] Opening a UTF-16 LE file and saving it unchanged leaves it byte-identical.
- [ ] Advanced Save Options lets the user save as UTF-8 without signature with LF endings; a hex dump confirms it.
- [ ] Closing a modified editor shows the Yes/No/Cancel save prompt; Cancel keeps it open.
- [ ] Closing an editor after `BEGIN TRAN` shows the uncommitted-transactions prompt; Yes commits.
- [ ] Opening the same file twice activates the existing tab.
- [ ] After `USE otherdb`, the tab title shows the new database.
- [ ] Dragging the split handle shows two views of the same text.

## 12. Dependencies
SH-001, SH-004, SH-006, QE-002, QE-003, QE-005, QE-006, QE-007, DLG-001, DLG-010.

## 13. Sources
- Reference captures (version 22.12): `docs/reference-captures/messages.md` MSG-CLOSE-MODIFIED; `context-menus.md` C-EDITOR, SHELL-QE-OPEN, C-TAB; `menus.md` M-QUERY-CONNECTION-QE, M-QUERY-RESULTSTO-QE; `results-grid.md` G-Q1-RESULT-LEFT, G-Q3-EXECUTING; `table-designer.md` T-SAVEPROMPT.
- https://learn.microsoft.com/ssms/f1-help/database-engine-query-editor-sql-server-management-studio (screenshots `new-query.png`, `context-menu.png`, `context-menu-connections.png`, `context-menu-results.png`)
- https://learn.microsoft.com/ssms/scripting/open-an-editor-sql-server-management-studio
- https://learn.microsoft.com/ssms/scripting/manage-the-editor-and-view-mode
- https://learn.microsoft.com/ssms/quickstarts/ssms-connect-query-sql-server (screenshot `query-results.png`: tab title, layout, status bar)
- https://learn.microsoft.com/ssms/menu-help/save-as
- https://learn.microsoft.com/ssms/menu-help/advanced-save-options
- https://learn.microsoft.com/ssms/menu-help/save-changes
- https://learn.microsoft.com/ssms/menu-help/options-query-execution (save prompt and open-transaction options)
- https://learn.microsoft.com/ssms/solution/manage-files-with-encoding
- https://learn.microsoft.com/ssms/scripting/print-code-and-results
- https://learn.microsoft.com/ssms/rename-tabs
- https://learn.microsoft.com/ssms/quickstarts/work-with-query-results
- Screenshots in `research/screenshots/`: `screenshot_20261116_004754.png`, `screenshot_20261116_004803.png`, `color-theme-options.png`, `tab context menu.png`.
