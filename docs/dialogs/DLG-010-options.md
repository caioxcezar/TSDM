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
Modal dialog `Options`, 760×480, resizable.

```
+-- Options ---------------------------------------------------------- [X] +
| [Search Options (Ctrl+E)    ]  |  <page title>                           |
| ⊟ Environment                  |                                         |
|     General                    |  (page content)                         |
|     Fonts and Colors           |                                         |
|     Keyboard                   |                                         |
|     Startup                    |                                         |
|     Tabs and Windows           |                                         |
| ⊟ Text Editor                  |                                         |
|   ⊞ All Languages              |                                         |
|   ⊟ Transact-SQL               |                                         |
|       General                  |                                         |
|       Tabs                     |                                         |
|       IntelliSense             |                                         |
|     Editor Tab and Status Bar  |                                         |
| ⊟ Query Execution              |                                         |
|     General  Advanced  ANSI    |                                         |
| ⊟ Query Results                |                                         |
|     General  Results to Grid  Results to Text                            |
| ⊟ Object Explorer              |                                         |
|     General  Commands  Scripting                                         |
| ⊟ Designers                    |                                         |
|     Table Designer             |                                         |
| ⊟ Output Window                |                                         |
|     General                    |                                         |
+--------------------------------+-----------------------------------------+
|                                               [ OK ]  [ Cancel ]         |
+--------------------------------------------------------------------------+
```

The reference names its fourth and fifth groups after the engine product
("… ▸ SQL Server ▸ General"); TSDM flattens them to `Query Execution` and `Query Results`, and
names the tree group `Object Explorer`. Version 22 is migrating pages to a new tabbed "unified
settings" document; TSDM keeps the classic dialog. `UNSPECIFIED (OQ-020)`.

Pages marked † below are not in the source snapshot.

## 5. Controls

### Environment ▸ General (documented)
| Setting | Type | Default |
| --- | --- | --- |
| Color theme † | drop-down: Use system setting, Light, Dark | Use system setting |
| Close button affects active tool window only | check | on |
| Auto Hide button affects active tool window only | check | off |
| Items shown in Window menu / in recently used lists † | spin | 10 / 10 |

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

The source says color changes need a new session; TSDM applies them to open windows on OK.

### Environment ▸ Keyboard (documented)
| Control | Behavior |
| --- | --- |
| Keyboard scheme | drop-down, one value `Default`; `Reset` button. |
| Show commands containing | filter box over the command list †. |
| Command list; Shortcuts for selected command; Remove | † |
| Press shortcut keys; Use new shortcut in (Global / Text Editor / Results Grid / Object Explorer); Assign; "Shortcut currently used by" | † |
| **Query Shortcuts** sub-page | Grid `Shortcut | Stored Procedure`: rows Alt+F1 `sp_help`, Ctrl+F1 (reserved, read-only), Ctrl+1 `sp_who`, Ctrl+2 `sp_lock`, Ctrl+3 … Ctrl+0 empty. Shortcut column read-only; Stored Procedure column editable text. Note under the grid: changes apply to newly opened query windows. Button `Restore Defaults`. |

### Environment ▸ Startup (documented)
| Setting | Type | Default |
| --- | --- | --- |
| At startup | drop-down: Open Object Explorer; Open new query window; Open Object Explorer and query window; Open Object Explorer and Activity Monitor; Open empty environment | Open Object Explorer |
| Hide system objects in Object Explorer | check | off |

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

### Query Results ▸ General †
Default destination for results: Results to grids | Results to text | Results to file (grids).
Default location for saving query results: folder (`~/Documents/TSDM`). Play a sound when a
query batch completes (off) — omitted.

### Query Results ▸ Results to Grid / Results to Text
QE-008 §5 pages. Version 22.4 adds, on Results to Grid, a setting for how JSON in text columns
is displayed (plain | link) †.

### Object Explorer ▸ General †
Group objects by schema by default (off; version 22.4).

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
1. Opens on the page that was open last time. The search box filters the tree to pages whose
   title or setting labels contain the text.
2. All pages edit a working copy. **OK** validates every visited page, saves, applies, closes.
   **Cancel** discards everything, including changes on pages no longer visible.
3. Application of changes: fonts/colors, tabs, status bar → immediately on open windows;
   Query Execution/Results defaults, query shortcuts → new editors only; Hide system objects →
   next connect; SQL Client output channel → after restart (a notice says so).
4. Storage: `$XDG_CONFIG_HOME/tsdm/settings.json`, one key per setting, only non-default values
   written. Unknown keys are preserved (forward compatibility). Corrupt file → renamed
   `.bad`, defaults used, one-time notice.
5. No import/export of the reference app's settings files (out of scope). `Reset All Settings`
   † button on Environment ▸ General asks for confirmation and deletes `settings.json`.
6. Each page has implicit "reset page" via the property grid context menu or its own button
   where shown.

## 8. Keyboard shortcuts
Ctrl+E focus search · Up/Down navigate tree · Enter OK · Esc Cancel · F1 help for the page.

## 9. SQL it runs
None.

## 10. Linux adaptation
- Settings are JSON files under XDG directories instead of the registry/user-profile store.
- Font list comes from fontconfig; the default editor font is the `monospace` alias.
- The Keyboard page shows a note listing desktop-level shortcut conflicts (SH-007 §10).
- File-extension association page is replaced by the `.desktop` MIME registration (SH-001).
- Extra "File defaults" page for encoding and line endings.

## 11. Acceptance criteria
- [ ] Tools ▸ Options opens a dialog with the tree groups Environment, Text Editor, Query Execution, Query Results, Object Explorer, Designers, Output Window.
- [ ] Environment ▸ Startup offers the five documented startup actions and the Hide system objects check box.
- [ ] Changing "Value for Select Top <n> Rows command" to 500 changes the table context menu label and generated script.
- [ ] Changing the Text Editor font size updates open editors on OK.
- [ ] Changing a Keyword color updates syntax coloring on OK; Use Defaults restores it.
- [ ] Query Shortcuts shows Alt+F1 `sp_help`, Ctrl+1 `sp_who`, Ctrl+2 `sp_lock`; editing Ctrl+3 takes effect in new editors.
- [ ] Query Execution ▸ General shows the QE-008 fields plus the SQLCMD-mode, save-prompt and open-transaction check boxes.
- [ ] Object Explorer ▸ Scripting lists the documented options with the documented defaults.
- [ ] Cancel discards changes made on several pages.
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
