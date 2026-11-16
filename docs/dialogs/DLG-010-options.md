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
- Top: search box (filters to matching settings across all categories), **Filter** (`All
  Settings`, `Modified Settings` †), **Applies to** (`user` only in TSDM), and **Edit user
  settings as JSON** (opens `settings.json` in a text editor tab).
- A gear icon appears beside a setting on hover with `Reset to default` and `Copy setting ID` †.
- The reference tree has more nodes (Projects and Solutions, Languages, Preview Features, Azure
  Services, GitHub, Source Control, Always On, Windows Forms Designer); those are out of scope.
  The reference names the Object Explorer node "SQL Server Object Explorer".

Version 22 is still migrating pages into this layout (release notes 22.6 moved IntelliSense and
Query Shortcuts); every page the reference still shows as a classic dialog is presented in TSDM
in the same unified layout.

Settings marked † below appear neither in the documentation nor in the version 22 screenshots;
their labels and defaults are best guesses, `UNSPECIFIED (OQ-020)`.

## 5. Controls

### Environment ▸ General (version 22 screenshots; the two Close/Auto Hide items also documented)
| Setting | Type | Default |
| --- | --- | --- |
| Items to show in Window menu | number | 10 |
| Items to show in recently used files list | number | 10 |
| Show status bar | check | on |
| Close button affects active tool window only | check | on |
| Auto Hide button affects active tool window only | check | off |
| On startup, open | drop-down (SH-001 §7) | Open Object Explorer |
| Color theme (Visual Experience) | drop-down: Use system setting, Light, Dark | Use system setting |
| Editor Appearance (Visual Experience) | drop-down: Match Theme, Light, Dark | Match Theme |

### Environment ▸ Connection Dialog (version 22)
| Setting | Type | Default |
| --- | --- | --- |
| Connection dialog style | drop-down: Classic, Modern (P2-017) | Classic |
| Automatically select the most recent connection | check | on |

### Environment ▸ Fonts and Colors (documented)
```
| Show settings for: [Text Editor                    ▾]  [ Use Defaults ] |
| Font (bold type indicates fixed-width fonts):          Size:            |
| [DejaVu Sans Mono                                ▾]    [10   ▾]         |
| Display items:              Item foreground: [■ Default ▾] [ Custom... ]|
| +------------------------+  Item background: [□ Default ▾] [ Custom... ]|
| | Plain Text             |  [ ] Bold                                    |
| | Selected Text          |  Sample:                                     |
| | Comment                |  +--------------------------+                |
| | Keyword                |  |  AaBbCcXxYyZz            |                |
| | ...                    |  +--------------------------+                |
```
| Control | Behavior |
| --- | --- |
| Show settings for | `Text Editor`, `Printer`, `[All Text Tool Windows]`, `Find Results Window` †P2, `Output Window`, `Grid Results`, `Execution Plan` (P2), `Text Results`. (The reference's business-intelligence entry is dropped.) |
| Use Defaults | Resets the selected category. |
| Font / Size | Installed fonts, fixed-width in bold; sizes 6–24. Applies to all display items of the category. |
| Display items | For Text Editor: Plain Text, Selected Text, Inactive Selected Text, Indicator Margin, Line Number, Visible White Space, Brace Matching, Collapsible Text, Comment, Identifier, Keyword, Number, Operator, String, SQL String, SQL Operator, SQL Stored Procedure, SQL System Function, SQL System Table, SQLCMD Command, Template Parameter, Syntax Error, Bookmark † (set partly documented). |
| Item foreground / background + Custom... | Named palette + color picker. |
| Bold | Per item. |
| Sample | Live preview. |

The source says color changes need a new session; TSDM applies them to open windows immediately.

### Environment ▸ Keyboard (documented)
| Control | Behavior |
| --- | --- |
| Keyboard scheme | drop-down, one value `Default`; `Reset` button. |
| Show commands containing | filter box over the command list †. |
| Command list; Shortcuts for selected command; Remove | † |
| Press shortcut keys; Use new shortcut in (Global / Text Editor / Results Grid / Object Explorer); Assign; "Shortcut currently used by" | † |
| **Query Shortcuts** sub-page | Grid `Shortcut | Stored Procedure`: rows Alt+F1 `sp_help`, Ctrl+F1 (reserved, read-only), Ctrl+1 `sp_who`, Ctrl+2 `sp_lock`, Ctrl+3 … Ctrl+0 empty. Shortcut column read-only; Stored Procedure column editable text. Note under the grid: changes apply to newly opened query windows. Button `Restore Defaults`. |

### Environment ▸ Startup (version 21 page; version 22 moved these to General)
The version 21 **At startup** option is the version 22 **On startup, open** setting above.
**Hide system objects in Object Explorer** (check, default off) moves to Object Explorer ▸
General in TSDM.

### Environment ▸ Tabs and Windows †
| Setting | Default |
| --- | --- |
| Insert new tabs to the right of existing tabs | off |
| Show pin button in unpinned tabs | on |
| Show close button on document tabs | on |
| Tab layout (Top / Left / Right) | Top |
| Show pinned tabs in a separate row | off |

### Text Editor ▸ All Languages / Transact-SQL ▸ General †
Statement completion: Auto list members (on), Parameter information (on). Settings: Enable
virtual space (off), Word wrap (off), Show visual glyphs for word wrap (off), Apply Cut or Copy
commands to blank lines when there is no selection (on). Display: Line numbers (off), Enable
single-click URL navigation (on), Navigation bar (off).

### Text Editor ▸ Transact-SQL ▸ Tabs †
Indenting: None / Block / Smart (Smart). Tab size 4. Indent size 4. Insert spaces / Keep tabs
(Keep tabs).

### Text Editor ▸ Transact-SQL ▸ IntelliSense (documented items)
Enable IntelliSense (on); Underline errors (on) †; Outline statements (on) †; Maximum script
size (1MB †); Casing for built-in function names (Upper Case †). See QE-004.

### Text Editor ▸ Editor Tab and Status Bar †
Status bar content: Display server name / database name / login name / row count / execution
time (Elapsed | End) — all on, Elapsed. Status bar layout: location Bottom | Top; colors for
single and group connections. Tab text: include database name, file name, login name, server
name (all on). See QE-001, QE-007.

### Text Editor ▸ File defaults † (Linux addition)
Default encoding for new files (UTF-8 with signature); Default line endings for new files
(Unix (LF) | Windows (CR LF)); Fallback encoding when opening files without BOM (Windows-1252).

### Query Execution ▸ General / Advanced / ANSI
Exactly the pages of QE-008 §5, as defaults for new editors, plus the three check boxes that
exist only here (open new queries in SQLCMD mode; prompt to save unsaved query windows; check
for open transactions) and the version-22 defaults (include actual plan / client statistics /
live statistics by default).

### Query Results ▸ SQL Server ▸ General
| Setting | Default |
| --- | --- |
| Default destination for results (documented) | Results to grids |
| Query results directory (documented) | `~/Documents/TSDM` |

### Query Results ▸ Results to Grid / Results to Text
QE-008 §5 pages. Version 22.4 adds, on Results to Grid, a setting for how JSON in text columns
is displayed (plain | link) †.

### Object Explorer ▸ General
| Setting | Default |
| --- | --- |
| Group objects by schema (version 22.4 release notes) | off |
| Hide system objects in Object Explorer (documented) | off |

### SQL Formatter (version 22.7+, P2-018)
Subcategories General, Alignment, Paths, Formatting, Indentation, Multiline, New Line, Spacing
(documented). Detailed settings in P2-018.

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

### Object Explorer ▸ Scripting (documented; defaults as documented)
| Category | Setting | Default |
| --- | --- | --- |
| General scripting options | Delimit individual statements | False |
| | Include descriptive headers | True |
| | Include enabling vardecimal compression | False |
| | Script change tracking | False |
| | Script full-text catalogs | False |
| | Script USE `<database>` | True |
| Object scripting options | Check for object existence | False |
| | Generate script for dependent objects | False |
| | Schema qualify object names | False (TSDM: True †, unqualified names are rarely wanted) |
| | Script data compression options | False |
| | Script extended properties | False |
| | Script owner | False |
| | Script permissions | True |
| Table/View options | Convert user-defined data types to base types | False |
| | Generate SET ANSI PADDING commands | True |
| | Include collation | True |
| | Include IDENTITY property | True |
| | Schema qualify foreign key references | True |
| | Script bound defaults and rules | True |
| | Script CHECK constraints | True |
| | Script defaults | False |
| | Script file groups | False |
| | Script foreign keys | False |
| | Script full-text indexes | False |
| | Script indexes | True |
| | Script partition schemes | False |
| | Script primary keys | True |
| | Script statistics | False |
| | Script triggers | False |
| | Script unique keys | False |
| | Script view columns | False |
| | Include DRI system names | False |
| Version options | Match script settings to source | True (fixed in TSDM; the three "Script for …" rows are read-only) |

### Designers ▸ Table Designer (documented)
| Setting | Default |
| --- | --- |
| Override connection string time-out value for table designer updates | on † |
| Transaction time-out after (seconds) | 30 † |
| Auto generate change scripts | off |
| Warn on null primary keys | off † |
| Warn about difference detection | on † |
| Warn about tables affected | on † |
| Prevent saving changes that require table re-creation | on |

(The diagram options — default table view, launch add-table dialog — are omitted.)

### Output Window ▸ General (documented channels)
Check list of logging channels: Object Explorer (off), SQL Client (off; needs restart), Activity
Monitor (off; P2). Telemetry and cloud channels are omitted.

## 6. Menus & context menus
None.

## 7. Behavior
1. Tools ▸ Options opens the Options tab (or activates it if open) on the category used last.
   The search box filters the tree and the page to settings whose label or description contains
   the text.
2. **Changes apply immediately** as in the version 22 settings page (there is no OK or Cancel in
   the screenshots): each edit is validated, saved to `settings.json` and applied. Invalid
   values show an inline message and are not saved.
3. What an applied change affects: fonts/colors, tabs, status bar, theme → open windows at once;
   Query Execution/Results defaults and query shortcuts → editors opened afterwards; Hide system
   objects → next connect; SQL Client output channel → after restart (a notice says so).
4. Storage: `$XDG_CONFIG_HOME/tsdm/settings.json`, one key per setting, only non-default values
   written. Editing the file through **Edit user settings as JSON** and saving it reloads the
   settings. Unknown keys are preserved. Corrupt file → renamed `.bad`, defaults used, one-time
   notice.
5. `Reset to default` on a setting's gear menu restores that setting. `Reset All Settings` † at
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
- [ ] No page mentions PowerShell, cloud services or the companion tool.

## 12. Dependencies
SH-001, SH-006, SH-007, QE-002, QE-004, QE-008, OE-001, OE-006, OE-007, DLG-008.

## 13. Sources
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
