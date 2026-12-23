# DLG-010 Options (Tools ▸ Options)

## 1. ID & name
`DLG-010` Options dialog

## 2. Purpose
Central settings dialog. Lists every options page relevant to phase 1 features, each setting
with its default, and how settings are stored.

## 3. Phase / Priority
Phase 1. Priority: must for the dialog frame, persistence, and the pages Environment ▸ Startup,
Fonts and Colors, Keyboard; Query Execution ▸ General; Object Explorer ▸ Commands. Should for
the remaining pages.

## 4. Layout
Version 22 opens Options as a **document tab** named `Options` (the "unified settings" layout),
shown in the screenshots `research/screenshots/unified-settings.gif` and
`sql-server-management-studio-22-preview-008.png`. TSDM adopts this layout.

```
| Options  📌 X | SQLQuery1.sql - … |                                                          |
+---------------------------------------------------------------------------------------------+
| [Search Settings                     🔍 ▾]  Filter: [All Settings ▾]  Applies to: [user ▾]  |
|                                             [📝 Edit user settings as JSON]                 |
+------------------------------+--------------------------------------------------------------+
| ⌄ All Settings               |  All Settings > Environment                                  |
|   › Environment              |  General ⓘ                                                   |
|   › Text Editor              |  ⚙ Items to show in Window menu                              |
|   › Query Execution          |     [10                    ]                                 |
|   › Query Results            |    Items to show in recently used files list                 |
|   › Object Explorer          |     [10                    ]                                 |
|   › Designers                |    [x] Show status bar                                       |
|     Connection Dialog        |        Displays the status bar at the bottom of the window.  |
|     Output Window            |    [x] Close button affects active tool window only          |
|     SQL Formatter            |    [ ] Auto Hide button affects active tool window only      |
|     XEvent Profiler          |    On startup, open                                          |
|                              |     [Open Object Explorer          ▾]                        |
|                              |  Visual Experience                                           |
|                              |    Color theme   [Use system setting ▾]                      |
|                              |    Editor Appearance [Match Theme ▾]                         |
+------------------------------+--------------------------------------------------------------+
| Open settings documentation                                                                 |
+---------------------------------------------------------------------------------------------+
```

- Left: category tree. Selecting a category scrolls the right pane to it; the right pane is one
  long scrolling page of all settings in the selected branch, each group with a heading and
  each setting with label, editor and optional description line (as in the screenshots).
- Top: search box (placeholder `Search Settings`, with a drop-down arrow; filters to matching
  settings across all categories and shows `Search results for '<text>'`), **Filter**
  (`All Settings`; other values †), **Applies to** (`user (current install)`; `user` only in
  TSDM), and **Edit user settings as JSON** (opens `settings.json` in a text editor tab).
- Selecting a node shows a breadcrumb heading (`All Settings > Environment > General`) and, for a
  parent node, all of its child pages one after another. Bottom left: `Do you like this
  experience?` with thumbs up/down (dropped in TSDM).
- A gear icon appears to the left of a setting on hover (O-FRAME). Its menu (C-OPTIONS-GEAR,
  2026-11-19): `Reset property to default value` (disabled while the value is the default) and
  `Send feedback`. TSDM keeps only `Reset property to default value`.
- There are no OK/Cancel buttons. Pages not yet migrated show `These settings haven't been
  migrated yet. Links will open in the legacy Options dialog.` and a link (Keyboard, File
  Extension, Editor Tab and Status Bar, Import and Export Settings; D-OPTIONS-LEGACY); TSDM
  presents every page in the unified layout.
- The reference tree has more nodes (Projects and Solutions, Languages, Preview Features, Azure
  Services, GitHub, Source Control, Always On, Windows Forms Designer); those are out of scope.
  The reference names the Object Explorer node "SQL Server Object Explorer".

Version 22 is still migrating pages into this layout (release notes 22.6 moved IntelliSense and
Query Shortcuts); every page the reference still shows as a classic dialog is presented in TSDM
in the same unified layout.

Every page below was captured from version 22.12 (`docs/reference-captures/options.md`).
Labels and defaults are the captured ones unless a row says "TSDM". The legacy pages and the gear
menu were captured on 2026-11-19 (D-OPTIONS-LEGACY, C-OPTIONS-GEAR). Settings still marked † were
not visible in the captures and belong to OQ-048.

## 5. Controls

### Environment ▸ General
| Setting | Type | Default |
| --- | --- | --- |
| Items to show in Window menu | number | 10 |
| Items to show in recently used files list | number | 10 |
| Show status bar | check | on |
| Close button affects active tool window only | check | on |
| Auto Hide button affects active tool window only | check | off |
| Check for updates on startup † (TSDM addition, S-38; shown only in the AppImage and the Windows portable build) | check | on |

**Startup** sub-page, caption `On startup, open`, check boxes with descriptions:
`Open most recent solution` (off; P2-005), `Open Query Window` (off), `Open Object Explorer`
(on), and indented under it `Open Activity Monitor` (off; P2-002), available only while Open
Object Explorer is checked. TSDM keeps the same four, with the reference descriptions
(`docs/reference-captures/options.md`); SH-001 §7 Startup describes what each one does.

**Visual Experience**: `Color theme` (TSDM: Use system setting plus the 13 named themes of SH-001;
default Use system setting), `System light theme` (Light) and `System dark theme` (Dark), each
listing all 13 named themes as the reference does, `Editor appearance` (Match
Theme), `Use Windows High Contrast settings` (on; TSDM: follow the desktop high-contrast
setting), `Apply title case styling to menu bar` (on), `Use compact menu bar` (on; dropped),
`Optimize rendering for screens with different pixel densities` (off; dropped), `Hide Copilot
Badge`, `Enable colorized output`, `Use hardware graphics acceleration`, `Enable rich client
visual experience` (dropped).

### Environment ▸ AutoRecover (`could`)
`Automatically back up unsaved files` (on), `Backup interval (minutes)` 5, `AutoRecover
information lifetime (days)` 7.

### Environment ▸ Documents (QE-001)
| Setting | Default |
| --- | --- |
| Detect when file is changed outside the environment | on |
| ↳ Reload modified files unless there are unsaved changes | on |
| Allow editing of read-only files; warn when attempting to save | on |
| Open file using directory of currently active document | on |
| Check for consistent line endings on load | on |
| Save documents as Unicode when data cannot be saved in codepage | off |
| Save files with a specific encoding (+ `Save encoding` drop-down) | off |

The reload row and `Save encoding` are indented and enabled only while their parent check box is
on. `Save encoding` lists the Advanced Save Options encodings (QE-001 §7 Saving 2) and defaults to
Western European (Windows) - Codepage 1252. The rows the reference shows for features TSDM does not
have (global undo, Miscellaneous files, saving in the background) are dropped. Behavior: QE-001 §7
Opening files 6–9 and Saving 6.

### Environment ▸ International Settings (ADR-0002)
| Setting | Type | Default |
| --- | --- | --- |
| Language | drop-down: Use system setting, then each shipped language under its own name (English, Português (Brasil)) | Use system setting |

`Use system setting` and the description are TSDM's own; the reference points to its installer for
more languages. The choice changes only the interface text; numbers and dates keep following the OS
locale. A regional or unsupported value written by hand shows the shipped language it resolves to.

### Connection Dialog (top-level node in version 22)
| Setting | Type | Default |
| --- | --- | --- |
| Connection Experience | drop-down: Classic, Modern | Modern, as in the reference (project decision, 2026-12-17) |
| Layout | drop-down: Vertical, Horizontal | Vertical (P2-017) |
| Automatically select the most recent connection | check | on |

### Environment ▸ Fonts and Colors (version 22 unified layout)
```
| Show settings for: [Text Editor              ▾]                                  |
| Showing settings for the Light theme                                              |
| Font: [▤ Cascadia Mono                        ▾]                                  |
| Size: [10                                     ▾]                                  |
| Display items: [Search items                   ]                                  |
| +----------------------+------------+------------+-------------+----------------+ |
| | Item               ▾ | Foreground▾| Background▾| Font style ▾| Preview        | |
| | Plain Text           | [■ ▾]      | [□ ▾]   🔗 | [None    ▾] | ij = I::oO(0xB81l); |
| | Selected Text        |            | [■ ▾]      |             | ...            | |
| | ...                  |            |            |             |                | |
| +----------------------+------------+------------+-------------+----------------+ |
| [Reset category to defaults]  [Reset all categories to defaults]                  |
```
| Control | Behavior |
| --- | --- |
| Show settings for | `Text Editor`, `Printer`, `[All Text Tool Windows]`, `Find Results Window` (P2), `Output Window`, `Grid Results`, `Execution Plan` (P2), `Text Results` † (only `Text Editor` was seen). |
| Theme caption | `Showing settings for the <Light|Dark> theme`: colors are stored per theme. |
| Font / Size | Installed fonts (icon marks fixed-width); sizes 6–24. Default Text Editor font in the reference: Cascadia Mono 10; TSDM: the desktop's monospace font at 10 pt. |
| Display items | Search box `Search items`, then a grid with columns `Item`, `Foreground`, `Background`, `Font style`, `Preview`; a link icon shows that a color follows another item. Text Editor items start with Plain Text, Selected Text, Inactive Selected Text, Indicator Margin, Line Number, Visible White Space, Active Statement, then the ANSI colors and the SQL items (Comment, Keyword, Number, Operator, String, SQL String, SQL Operator, SQL Stored Procedure, SQL System Function, SQL System Table, SQLCMD Command, Template Parameter, Syntax Error, Bookmark †). |
| Foreground / Background | Color swatch drop-downs with a palette and custom color. |
| Font style | `None`, `Bold` †. |
| Preview | Sample text `ij = I::oO(0xB81l);` in the item's colors. |
| Reset category to defaults / Reset all categories to defaults | Buttons, disabled while nothing differs from the defaults. |

The source says color changes need a new session; TSDM applies them to open windows immediately.

### Environment ▸ Keyboard
The key-binding part is not migrated in version 22: the link `Keyboard` opens the legacy dialog
(D-OPTIONS-LEGACY). TSDM shows the same controls in the unified layout, top to bottom:

| Control | Behavior |
| --- | --- |
| `Apply the following additional keyboard mapping scheme:` | drop-down, one value `(Default)`; `Reset` button beside it restores every binding. |
| `Show commands containing:` | text box filtering the command list below as you type. |
| Command list | TSDM command IDs (F-07), sorted A–Z. |
| `Shortcuts for selected command:` | drop-down of the selected command's bindings (disabled when it has none); `Remove` deletes the chosen one. |
| `Use new shortcut in:` | scope drop-down, default `Global`; TSDM values Global / Text Editor / Results Grid / Object Explorer †. |
| `Press shortcut keys:` | captures a key chord; `Assign` binds it in the chosen scope. |
| `Shortcut currently used by:` | read-only drop-down listing commands that already use the typed chord. |

**Query Shortcuts** (captured): grid `Query shortcuts` with columns `Shortcut` and `Stored
Procedure`, rows Alt+F1 `sp_help`, Ctrl+F1 (empty), Ctrl+1 `sp_who`, Ctrl+2 `sp_lock`, Ctrl+3 …
Ctrl+0 empty (the defaults show in gray). An `Edit` button (pencil icon) under the grid edits the
selected row. Check box `Execute stored procedure shortcuts without additional execution options`
(off). Changes apply to newly opened query windows.

### Environment ▸ Startup (version 21 page; version 22 moved these to General)
The version 21 **At startup** option is the version 22 **On startup, open** setting above.
**Hide system objects in Object Explorer** (check, default off) moves to Object Explorer ▸
General in TSDM.

### Environment ▸ Tabs (SH-006)
| Page | Setting | Default |
| --- | --- | --- |
| Document Tabs | Tab layout (Top / Left / Right †) | Top |
| | ↳ Tab Sorting (disabled with Top) | Alphabetical |
| | ↳ Insert new tabs to the right of existing tabs | off |
| | ↳ Show tabs in multiple rows | off |
| | ↳ Toggle multiple rows with mouse wheel | on |
| | ↳ Show invisible tabs in italic in tab dropdown menu | off |
| | ↳ Show pinned tabs in a separate row | off |
| | Bold text on selected tabs | on |
| | Minimum tab width | 60 |
| | Maximum tab width | 215 |
| | Show Close button on document tabs | on |
| | Show Close button in the document well | off |
| | Dirty indicator | Default |
| | Tab colorization method | None |
| Pinned Tabs | Show Pin button on unpinned tabs | on |
| | Maintain pin status if document is removed from well | off |
| Preview Tab | Allow new files to be opened in the preview tab | on |
| | ↳ Preview selected files in Solution Explorer (Alt+click to avoid previewing) | on (P2-005) |
| | ↳ Preview selected files in Find Results | on (P2-006) |
| | ↳ Preview selected files in Navigate To | on (dropped: TSDM has no Navigate To) |
| Tool Window Tabs | Minimum tab width / Maximum tab width | 60 / 215 |

### Environment ▸ Windows (SH-006)
`These floating windows are owned by the main window` = `Tool Windows`; `Keep the auto-hide
flyout open when it loses focus` (off); `Show auto-hidden windows on mouse over` (off); `Skip
confirmation when applying custom window layout` (off).

### Languages ▸ Transact-SQL ▸ General
Version 22 moved the language pages from Text Editor to a top-level **Languages** node
(`Defaults`, `Csharp`, `Markdown`, `Plain Text`, `Transact-SQL`, `XML`). TSDM shows only
`Transact-SQL` and calls the node "Text Editor ▸ Transact-SQL" in its own tree.
| Setting | Default |
| --- | --- |
| Enable virtual space | off |
| Word wrap | off |
| ↳ Show visual glyphs for word wrap | off (disabled) |
| Line numbers | **on** |
| Enable single-click URL navigation | on |
| Show Quick Info on hover | on |
| Navigation bar | **on** (TSDM: off, no navigation bar) |
| Apply Cut or Copy to blank lines when there is no selection | on |
| Statement Completion ▸ Auto list members | on |
| Statement Completion ▸ Parameter information | on |

### Languages ▸ Transact-SQL ▸ Scroll Bars
Show horizontal scroll bar (on), Show vertical scroll bar (on), Show annotations over vertical
scroll bar (on) with Show changes / marks / errors / caret position (all on), Vertical scroll bar
mode `Bar mode` (`Map mode` children disabled). `should`.

### Languages ▸ Transact-SQL ▸ Tabs
Indenting `Block` (list: None / Block / Smart †), Tab size 4, Indent size 4, Tab character
`Keep tabs` (other value `Insert spaces`). A note says adaptive formatting may override these.

### Languages ▸ Transact-SQL ▸ IntelliSense (QE-004)
Enable IntelliSense (on); Underline errors (on); Outline statements (on); Maximum script size
`1 MB` (list `100 KB`, `500 KB`, `1 MB`, `2 MB`, `5 MB`, `Unlimited`); Casing for built-in
function names `Upper case` (list `Upper case`, `Lower case`).

### Text Editor ▸ General and Display (shared editor settings; QE-002)
Captured defaults TSDM keeps: Drag and drop text editing (on), Cut or Copy the current line
without selection (on), Automatic delimiter highlighting (on), Track changes (on), Auto-detect
UTF-8 encoding without signature (on), Show whitespace (off), Highlight current line (on), Show
error squiggles (on), Show selection matches (on), Line spacing `1.0`, Show editing context in
the editor (on) with its nine cells Zoom Control, File health indicator, Line/Col, Selection,
Selection State, Insert/Overwrite, Tab/Space, Line endings, Encoding (all on).

### Text Editor ▸ Editor Tab and Status Bar
Legacy page in version 22.12, reached through a link (D-OPTIONS-LEGACY); a property grid. TSDM
shows the same settings in the unified layout:

| Group | Setting | Default |
| --- | --- | --- |
| Status Bar Content | Display execution time | Elapsed (Elapsed / End †) |
| Status Bar Content | Include database name | True |
| Status Bar Content | Include login name | True |
| Status Bar Content | Include row count | True |
| Status Bar Content | Include selected row and column | True |
| Status Bar Content | Include server name | True |
| Status Bar Layout and Colors | Group connections | Pink |
| Status Bar Layout and Colors | Single server connections | Khaki |
| Status Bar Layout and Colors | Status bar location | Bottom (Bottom / Top) |
| Tab Text | Include database name | True |
| Tab Text | Include file name | True |
| Tab Text | Include login name | True |
| Tab Text | Include server name | True |

The reference's `Misc ▸ IntellisensePreviewModeEnabled` is dropped. See QE-001, QE-007.

### Text Editor ▸ File defaults † (Linux addition)
Default encoding for new files (UTF-8 with signature); Default line endings for new files
(Unix (LF) | Windows (CR LF)); Fallback encoding when opening files without BOM (Windows-1252).

### Query Execution ▸ General / Advanced / ANSI
The Execution pages of QE-008 §5 set defaults for new editors. General includes the
open-transactions check shared with the per-editor dialog. Tools ▸ Options also provides default
check boxes for opening new queries in SQLCMD mode, including the actual plan, client statistics
and live query statistics, and prompting to save unsaved query windows. SQLCMD, execution plan,
and statistics defaults are saved for their respective features.

### Query Results ▸ SQL Server ▸ General
| Setting | Default |
| --- | --- |
| Default destination for results (documented) | Results to grids |
| Query results directory (documented) | `~/Documents/TSDM` |

The reference leaves Query results directory empty (placeholder `Example: c:\folder\subfolder`,
with a `...` browse button); TSDM's default is a TSDM choice. A third row, `Play the Windows
default beep when a query batch completes.` (off), is dropped.

### Query Results ▸ Results to Grid / Results to Text / Multiserver Results
QE-008 §5 pages, with these Options-only rows on Results to Grid: `Include column headers when
saving the results grid` (off) and the long labels `Display JSON as hyperlink` (on; description
`Display JSON in text columns as a hyperlink that will open in a new editor when clicked`),
`Maximum characters retrieved Non XML Data` (65535), `Maximum characters retrieved XML Data`
(2 MB). Multiserver Results here are check boxes: `Add login name to the results` (off), `Add
server name to the results` (on), `Merge results` (on). Defaults for the remaining unimplemented Grid drag-and-drop
behavior are saved for the feature that uses it. New editors take the Multiserver defaults
into Query Options ▸ Results ▸ Multiserver (QE-008 §5).

### Object Explorer ▸ General
| Setting | Default |
| --- | --- |
| Group objects by schema (version 22.4 release notes) | off |
| Hide system objects in Object Explorer (documented) | off |

### SQL Formatter (version 22.7+, P2-018)
Subcategories as captured in 22.12: Alignment, Formatting, General, Indentation, Multiline,
New Line, Spacing (no Paths page). Detailed settings in P2-018 §5, which lists the settings TSDM
shows on each page. They apply at the next format. `.editorconfig` files can override them per
folder (P2-018 §7.5).

### Object Explorer ▸ Commands (documented)
Property grid:

| Category | Setting | Default | In TSDM |
| --- | --- | --- | --- |
| Connection security | Trust server certificate for imported connections (Always / Prompt / Never) | Prompt | omitted (no import) |
| Drag/drop | Prepend dragged object name with schema and period | True | ✓ |
| Drag/drop | Surround object names with brackets when dragged | True | ✓ |
| Rename options | Prompt to confirm the renaming of schema objects | True | ✓ |
| Table and View options | Value for Edit Top `<n>` Rows command | 200 | ✓ |
| Table and View options | Value for Select Top `<n>` Rows command | 1000 | ✓ |
| Task dialogs | Remember task dialog position | False | ✓ |
| Audit Log Viewer, companion-tool path, PowerShell options | | | omitted |

### Object Explorer ▸ Scripting (captured version 22.12 defaults)
Version 22 shows these as check boxes with descriptions on four sub-pages. Several defaults
differ from the version 20/21 documentation used earlier; the captured values are authoritative.

| Category | Setting | Default |
| --- | --- | --- |
| General scripting options | Delimit individual statements | True |
| | Include descriptive headers | True |
| | Include enabling VarDecimal compression | False |
| | Include scripting parameters header | False |
| | Script change tracking | False |
| | Script full-text catalogs | False |
| | Script USE `<database>` | True |
| Object scripting options | Check for object existence | False |
| | Generate script for dependent objects | False |
| | Schema qualify object names | True |
| | Script Data Compression Options | True |
| | Script extended properties | True |
| | Script owner | False |
| | Script permissions | False |
| | Script XML Compression Options | True |
| Table and view options | Convert user-defined data types to base types | False |
| | Generate SET ANSI PADDING commands | False |
| | Include collation | False |
| | Include DRI System Names | False |
| | Include IDENTITY property | True |
| | Schema qualify foreign key references | True |
| | Script bound defaults and rules | False |
| | Script CHECK constraints | True |
| | Script defaults | True |
| | Script file groups | True |
| | Script foreign keys | True |
| | Script full-text indexes | False |
| | Script indexes | False |
| | Script partition schemes | True |
| | Script primary keys | True |
| | Script statistics | False |
| | Script triggers | False |
| | Script unique keys | True |
| | Script view columns | True |
| Version options | Match script settings to source | True (fixed in TSDM; the three "Script for database engine type / edition / server version" rows are shown disabled, as in the reference while the box is checked) |

The Generate Scripts wizard (DLG-009) has its own defaults that differ from these (for example
`Generate Script for Dependent Objects` True and `Script Indexes` True there).

### Designers ▸ Table and Database Designers ▸ Table Options (captured)
| Setting | Default |
| --- | --- |
| Override connection string time-out value for table designer updates | on |
| ↳ Transaction time-out after (seconds) | 30 |
| Auto generate change scripts | off |
| Warn on null primary keys | off |
| Warn about difference detection | on |
| Warn about tables affected | on |
| Prevent saving changes that require table re-creation | on |

(Diagram Options — `Default table view` Column Names, `Launch Add Table Dialog on New Diagram`
on — and Analysis Services Designers are omitted.)

### Output Window (captured)
| Setting | Default |
| --- | --- |
| Object Explorer (`Include object explorer logging in the output window`) | **on** |
| SQL Client (`Include SQL Client logging in the output window`) | off (needs restart) |
| Microsoft Entra Interactive authentication | off |
| Azure REST API | off (dropped) |
| SQL Management Objects (SMO) (drop-down) | None (TSDM: `Metadata queries` channel, same values †) |
| SQL Parser (drop-down) | None |

Activity Monitor logging (P2) is a TSDM addition.

### XEvent Profiler (P2-014)
`Stop session when the viewer is closed` (on), `Toolbar commands stop and restart the session`
(on).

## 6. Menus & context menus
None.

## 7. Behavior
1. Tools ▸ Options opens the Options tab (or activates it if open) on the category used last.
   The search box filters the tree and the page to settings whose label or description contains
   the text.
2. **Changes apply immediately** as in the version 22 settings page (there is no OK or Cancel in
   the screenshots): each edit is validated, saved to `settings.json` and applied. Invalid
   values show an inline message and are not saved.
3. What an applied change affects: fonts/colors, tabs, status bar, theme, language → open windows at once;
   Query Execution/Results defaults and query shortcuts → editors opened afterwards; Hide system
   objects → next connect; SQL Client output channel → after restart (a notice says so).
4. Storage: `$XDG_CONFIG_HOME/tsdm/settings.json`, one key per setting, only non-default values
   written. Editing the file through **Edit user settings as JSON** and saving it reloads the
   settings. Unknown keys are preserved. Corrupt file → renamed `.bad`, defaults used, one-time
   notice.
5. `Reset property to default value` on a setting's gear menu restores that setting. `Reset All Settings` † at
   the bottom of Environment ▸ General asks for confirmation and deletes `settings.json`.
6. No import/export of the reference app's settings files (out of scope).

## 8. Keyboard shortcuts
Ctrl+E focus search · Up/Down navigate tree · Esc returns focus to the previous document · F1 help for the page.

## 9. SQL it runs
None.

## 10. Linux adaptation
- Settings are JSON files under XDG directories instead of the registry/user-profile store.
- Font list comes from fontconfig; the default editor font is the `monospace` alias.
- The Keyboard page shows a note listing desktop-level shortcut conflicts (SH-007 §10).
- File-extension association page is replaced by the `.desktop` MIME registration (SH-001).
- Extra "File defaults" page for encoding and line endings.

## 11. Acceptance criteria
- [ ] Tools ▸ Options opens a document tab named `Options` with a search box, Filter, Applies to, Edit user settings as JSON, and the tree groups Environment, Text Editor, Query Execution, Query Results, Object Explorer, Designers, Connection Dialog, Output Window, SQL Formatter.
- [ ] Environment ▸ General shows the version 22 items in the table, including Show status bar, On startup, open, Color theme and Editor Appearance.
- [ ] Changing a setting takes effect without pressing any OK button and survives a restart.
- [ ] Edit user settings as JSON opens `settings.json`; changing a value there and saving updates the Options page.
- [ ] Changing "Value for Select Top <n> Rows command" to 500 changes the table context menu label and generated script.
- [ ] Changing the Text Editor font size updates open editors immediately.
- [ ] Changing a Keyword color updates syntax coloring immediately; Use Defaults restores it.
- [ ] Query Shortcuts shows Alt+F1 `sp_help`, Ctrl+1 `sp_who`, Ctrl+2 `sp_lock`; editing Ctrl+3 takes effect in new editors.
- [ ] Query Execution ▸ General shows the QE-008 fields plus the SQLCMD-mode, save-prompt and open-transaction check boxes.
- [ ] Object Explorer ▸ Scripting lists the documented options with the documented defaults.
- [ ] Settings persist across restarts in `~/.config/tsdm/settings.json`; deleting the file restores defaults.
- [ ] Typing "font" in the search box narrows the tree to Fonts and Colors.
- [ ] Environment ▸ International Settings ▸ Language switches open windows to the chosen language without a restart, and the choice survives one.
- [ ] No page mentions PowerShell, cloud services or the companion tool.

## 12. Dependencies
SH-001, SH-006, SH-007, QE-002, QE-004, QE-008, OE-001, OE-006, OE-007, DLG-008.

## 13. Sources
- Reference captures (version 22.12, 2026-11-16): `docs/reference-captures/options.md` — O-FRAME, O-TREE and every page transcribed there (Environment ▸ General/Startup/Visual Experience/Accounts/AutoRecover/Documents/Fonts and Colors/International Settings/Keyboard/Tabs/Windows, Languages ▸ Transact-SQL ▸ General/Scroll Bars/Tabs/IntelliSense, Text Editor ▸ General/Display/Advanced, Query Execution, Query Results, SQL Formatter, SQL Server Object Explorer ▸ Commands/General/Scripting, Designers, Connection Dialog, Output Window, XEvent Profiler).
- https://learn.microsoft.com/ssms/menu-help/options-environment-general-page
- https://learn.microsoft.com/ssms/menu-help/options-environment-fonts-and-colors-page
- https://learn.microsoft.com/ssms/menu-help/options-environment-keyboard-page
- https://learn.microsoft.com/ssms/menu-help/options-environment-startup-page
- https://learn.microsoft.com/ssms/menu-help/options-query-execution
- https://learn.microsoft.com/ssms/menu-help/options-sql-server-object-explorer-commands
- https://learn.microsoft.com/ssms/menu-help/options-sql-server-object-explorer-scripting
- https://learn.microsoft.com/ssms/menu-help/options-designers-table-and-database-designers-page
- https://learn.microsoft.com/ssms/menu-help/options-output-window-page
- https://learn.microsoft.com/ssms/scripting/configure-intellisense-sql-server-management-studio
- https://learn.microsoft.com/ssms/scripting/configure-editors-sql-server-management-studio
- https://learn.microsoft.com/ssms/scripting/change-font-color-size-and-style
- https://learn.microsoft.com/ssms/tutorials/ssms-configuration (screenshots `fontsandcolors.png`, `startup.png`)
- https://learn.microsoft.com/ssms/release-notes-22
- https://learn.microsoft.com/ssms/quickstarts/work-with-query-results (Query Results ▸ SQL Server ▸ General settings)
- https://learn.microsoft.com/ssms/quickstarts/ssms-connect-query-sql-server (Environment ▸ Connection Dialog)
- https://learn.microsoft.com/ssms/scripting/format-t-sql (SQL Formatter settings)
- Screenshots in `research/screenshots/`: `unified-settings.gif`, `sql-server-management-studio-22-preview-008.png`, `image_0005.png`.
