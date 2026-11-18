# Reference captures: Options and Query Options

Facts transcribed from the running reference app, version 22.12 (build 22.12.12405.243), English
(United States) UI, on 2026-11-16. Screenshots are local only (`research/captures/O-PAGE-nnn.png`,
taken in the order of this file; not committed).

Values shown are the values found on the capture machine. The profile was close to a fresh
install; values known to differ from the defaults are flagged (theme, UI language).

## O-FRAME — the Options surface

Tools ▸ Options... does **not** open a modal dialog. It opens a document tab titled `Options`
(with pin and close buttons) in the document well, next to query tabs. While it is active the
Query menu is hidden and the SQL Editor toolbar is disabled.

```
[Options ⊿ x] [SQLQuery1.s…]
[Search Settings              🔍 v] Filter: [All Settings v]  Applies to: [user (current install) v]  [Edit user settings as JSON]   …
+---------------------------+----------------------------------------------------------------+
| v All Settings            | All Settings > Environment > General (?)                       |
|   v Environment           |                                                                |
|     > General             |   <setting label>                                              |
|     > Visual Experience   |   [control]                                                    |
|       Accounts            |   <gray description line>                                      |
|       ...                 |                                                                |
| Do you like this          |                                                                |
| experience? [👍] [👎]     |                                                                |
+---------------------------+----------------------------------------------------------------+
```

- Left: a tree (≈ 300 px wide) with expand arrows; the selected node has an accent bar at its left.
- Right: a scrolling page. Its heading is a breadcrumb `All Settings > <category> > <page>`;
  selecting a parent node shows all its child pages one after another with section headings.
- Each setting: bold-ish label, the control under it (text box, drop-down ≈ 290 px wide, or
  check box with the label at its right), and an optional gray description line.
  Hovering a setting shows a gear icon at its left (per-setting menu).
- There are no OK / Cancel / Apply buttons: a change applies immediately.
- A few pages are not migrated and show: `These settings haven't been migrated yet. Links will
  open in the legacy Options dialog.` followed by a link with the page name.

### O-TREE — tree, top level (in order)
`All Settings` ▸ `Environment`, `Projects and Solutions`, `Text Editor`, `Languages`,
`Preview Features`, `Azure Services`, `Connection Dialog`, `Designers`, `GitHub`, `Network`,
`NuGet Package Manager`, `Output Window`, `Query Execution`, `Query Results`, `Source Control`,
`SQL Formatter`, `SQL Server Always On`, `SQL Server Object Explorer`, `XEvent Profiler`.

Environment children: `General` (child: `Startup`), `Visual Experience`, `Accounts`,
`AutoRecover`, `Documents`, `Extensions`, `Fonts and Colors`, `Import and Export Settings`,
`International Settings`, `Keyboard`, `Product Updates`, `Search`, `Security`, `Tabs`,
`Task List`, `Terminal`, `Windows`.

## Environment

### Environment ▸ General
| Setting (exact label) | Control | Value | Description text |
|---|---|---|---|
| Items to show in Window menu | number box | `10` | |
| Items to show in recently used files list | number box | `10` | |
| Show status bar | check box | checked | Displays the status bar. The status bar is located at the bottom of the IDE window and displays information about the progress of ongoing operations. |
| Close button affects active tool window only | check box | checked | |
| Auto Hide button affects active tool window only | check box | unchecked | |

### Environment ▸ General ▸ Startup
Section caption: `On startup, open`
| Setting | Control | Value | Description text |
|---|---|---|---|
| Open most recent solution | check box | unchecked | On startup, your most recent solution will be loaded in the solution explorer. If you had .sql files open in your previous session, they will be loaded and the connection dialog will open |
| Open Query Window | check box | unchecked | On startup, a new Query Window and the connection dialog will open |
| Open Object Explorer | check box | checked | On startup, Object Explorer and the connection dialog will open |
| Open Activity Monitor (indented under Open Object Explorer) | check box | unchecked | On startup, the Activity Monitor and the connection dialog will open |

### Environment ▸ Visual Experience
| Setting | Control | Value | Description text |
|---|---|---|---|
| Color theme | drop-down | `Cool Breeze` (machine setting; list in M-TOOLS-THEME-NC) | |
| System light theme | drop-down | `Light` | |
| System dark theme | drop-down | `Dark` | |
| Editor appearance | drop-down | `Match Theme` | |
| Use Windows High Contrast settings | check box | checked | |
| Apply title case styling to menu bar | check box | checked | |
| Use compact menu bar | check box | checked | Combines the title and menu bars to increase vertical space. |
| Use compact spacing in Solution Explorer | check box | unchecked | Reduces the item spacing in Solution Explorer to allow more elements to be shown. |
| Optimize rendering for screens with different pixel densities | check box | unchecked | |
| Hide Copilot Badge | check box | unchecked | |
| Enable colorized output | check box | unchecked | |
| **Effects** (section) | | | |
| Use hardware graphics acceleration | drop-down | `Automatic (Enable only when recommended)` | |
| Enable rich client visual experience | drop-down | `Automatic (Enable only when recommended)` | (long description about gradients and animations; not transcribed) |

(The page continues below the visible area; rows after these were not captured.)

### Environment ▸ Accounts
Group `Authentication Method` (caption: `Manage sign-in for Microsoft Entra ID and Microsoft accounts for this installation.`): drop-down `Windows authentication broker`.
| Setting | Control | Value |
|---|---|---|
| Authenticate across all tenants when adding accounts | check box | checked |
| Synchronize settings across devices and installs on this machine (enabling this may overwrite local settings) | check box | checked |
| Include GitHub Enterprise Cloud and GitHub Enterprise Server Accounts | check box | unchecked |
| Warn when running as a different user | check box | unchecked |

Group `Registered Azure Clouds`: grid with columns `Name`, `URL` (row `AzureCloud`,
`https://login.microsoftonline.com/`), buttons `Add`, `Remove`.

### Environment ▸ AutoRecover
| Setting | Control | Value |
|---|---|---|
| Automatically back up unsaved files | check box | checked |
| Backup interval (minutes) | number box | `5` |
| AutoRecover information lifetime (days) | number box | `7` |

### Environment ▸ Documents
| Setting | Control | Value |
|---|---|---|
| Detect when file is changed outside the environment | check box | checked |
| Reload modified files unless there are unsaved changes (indented) | check box | checked |
| Allow editing of read-only files; warn when attempting to save | check box | checked |
| Open file using directory of currently active document | check box | checked |
| Check for consistent line endings on load | check box | checked |
| Display warning when global undo will modify edited files | check box | checked |
| Show Miscellaneous files in Solution Explorer | check box | checked |
| Items saved in the Miscellaneous files project (indented) | number box | `0` |
| Save documents as Unicode when data cannot be saved in codepage | check box | unchecked |
| Automatically save files when Visual Studio is in the background | check box | unchecked |
| Save files with a specific encoding | check box | unchecked |
| Save encoding (indented) | drop-down, disabled | `Western European (Windows) - Code page 1252` |

### Environment ▸ Extensions
Caption: `These settings are used outside the product and can apply machine-wide.`
`Install updates automatically` (checked), `Load per user extensions when running as
administrator` (checked), `Automatic updates per extension` (drop-down `None`),
`Additional Extension Galleries` (grid Name/URL with `+ Add`, `Edit`, `Move up`, `Move down`,
`Remove`), `MCP Registries` (grid Name/URL). Out of scope for TSDM.

### Environment ▸ Fonts and Colors
| Control | Label | Value |
|---|---|---|
| drop-down | `Show settings for:` | `Text Editor` |
| caption | | `Showing settings for the Light theme` |
| drop-down with font icon | `Font:` | `Cascadia Mono` |
| drop-down | `Size:` | `10` |
| search box | `Display items:` | placeholder `Search items` |
| grid | columns `Item`, `Foreground`, `Background`, `Font style`, `Preview` | see below |
| button | `Reset category to defaults` | disabled |
| button | `Reset all categories to defaults` | disabled |

Grid rows visible without scrolling (each row: color swatch drop-downs, a link icon where
foreground/background follow another item, a font-style drop-down `None`, and a preview cell
showing `ij = I::oO(0xB81l);`): `Plain Text`, `Selected Text`, `Inactive Selected Text`,
`Indicator Margin`, `Line Number`, `Visible White Space`, `Active Statement`,
`ANSI Black Foreground`, `ANSI Blue Foreground`, `ANSI Bright Black Foreground`,
`ANSI Bright Blue Foreground`, … (the full display-item list was not scrolled).
Default editor font on this machine: **Cascadia Mono 10**.

### Environment ▸ Import and Export Settings
Not migrated: `These settings haven't been migrated yet. Links will open in the legacy Options
dialog.` + link `Import and Export Settings`.

### Environment ▸ International Settings
`Language` — description `Please use the Visual Studio Installer to add additional languages.` —
drop-down: `English (United States)` (set for this capture; the list also offered the Windows
language and the other installed pack).

### Environment ▸ Windows
Section `Floating Windows`: `These floating windows are owned by the main window` — description
`Floating windows that are owned by the main window do not appear in the taskbar, hide when the
main window minimizes, and are always on top of the main window.` — drop-down `Tool Windows`.
Section `Tool Windows`:
| Setting | Control | Value |
|---|---|---|
| Keep the auto-hide flyout open when it loses focus | check box | unchecked |
| Show auto-hidden windows on mouse over | check box | unchecked |
| Skip confirmation when applying custom window layout | check box | unchecked |

### Environment ▸ Keyboard
Section `Keyboard`: not migrated (`These settings haven't been migrated yet. Links will open in
the legacy Options dialog.` + link `Keyboard`). See O-KEYBOARD-LEGACY below if captured.

Section `Query Shortcuts`: grid `Query shortcuts` with columns `Shortcut`, `Stored Procedure`:
| Shortcut | Stored Procedure |
|---|---|
| Alt+F1 | `sp_help` (gray = fixed) |
| Ctrl+F1 | (empty) |
| Ctrl+1 | `sp_who` (gray = fixed) |
| Ctrl+2 | `sp_lock` (gray = fixed) |
| Ctrl+3 | (empty) |
| Ctrl+4 | (empty) |
| Ctrl+5 | (empty) |
| … | (list scrolls; further rows not captured) |

Button `Edit` (pencil icon) under the grid. Check box
`Execute stored procedure shortcuts without additional execution options`: unchecked.

### Environment ▸ Product Updates
Buttons `Refresh`, `Change update settings`; caption `Managed by the Visual Studio Installer.`;
`Automatically download updates` (checked); `Installation mode:` drop-down
`Install while downloading`; `Always update on close` (unchecked). Out of scope for TSDM.

### Environment ▸ Search
- Grid `Exclude files from search results`, column `Pattern`: `*\bin\*`, `*\obj\*`, `*\.*\*`;
  buttons `+ Add`, `Edit`, `Remove`; note `Files matching the specified patterns will be
  excluded from the following features: Find and Replace, All-In-One Search.`
- Section `Find and Replace`:
  | Setting | Value |
  |---|---|
  | Display No Results Found message | checked |
  | Display No More Results message | checked |
  | Display message when all occurrences replaced | checked |
  | Automatically populate Find What with text from editor | checked |
- Sub-section `Quick Find`: `Automatically limit search to selection` checked.
- Sub-section `Find in Files`: `Display malformed regular expression warning message` checked;
  `Keep search results by default` unchecked.
- Section `Find All References`: `Use editor background in the Find All References tool window`
  unchecked.

### Environment ▸ Security
Section `Certificates`: `Warn me about missing or invalid certificates` (unchecked);
`Warn me about certificates with status unknown or offline revocation errors` (disabled);
group `Trusted Certificates` (grid `Domain`, `Issuer`, `Serial Number`, `Thumbprint`; buttons
`View`, `Remove`). Section `Trust`: `Require a trust decision before opening content` (checked);
`Trust decision prompt` drop-down `Ask when opening content from the web`;
`Skip trust checks for temporary locations Visual Studio creates automatically` (unchecked);
grid `Trusted Locations` (`Path`, `Location Type`, `Trusted By`). Out of scope for TSDM.

### Environment ▸ Tabs
Section `Document Tabs`:
| Setting | Control | Value |
|---|---|---|
| Tab layout | drop-down | `Top` |
| Tab Sorting (indented) | drop-down, disabled | `Alphabetical` |
| Group tabs by project/path (indented) | check box, disabled | checked |
| Insert new tabs to the right of existing tabs (indented) | check box | unchecked |
| Show tabs in multiple rows (indented) | check box | unchecked |
| Toggle multiple rows with mouse wheel (indented) | check box | checked |
| Show invisible tabs in italic in tab dropdown menu (indented) | check box | unchecked |
| Show pinned tabs in a separate row (indented) | check box | unchecked |
| Bold text on selected tabs | check box | checked |
| Minimum tab width | number box | `60` |
| Maximum tab width | number box | `215` |
| Show Close button on document tabs | check box | checked |
| Show Close button in the document well | check box | unchecked |
| Dirty indicator | drop-down | `Default` |
| Tab colorization method | drop-down | `None` |

A section `Pinned Tabs` follows (see continuation below).

### Environment ▸ Task List
Grid `Tokens` (`Name`, `Priority`): `HACK` Normal, `UNDONE` Normal, `UnresolvedMergeConflict`
High; buttons `+ Add`, `Edit`, `Remove`; note `TODO is automatically supported`.

### Environment ▸ Terminal
Grid `Profiles` (`Default`, `Name`, `Shell Location`, `Arguments`): one row, default check,
`Developer PowerShell`, `C:\Windows\system32\WindowsPowerShell\v1.0\powershell.exe`; buttons
`+ Add`, `Edit`, `Set as default`, `Remove`. Out of scope for TSDM.

### Environment ▸ Tabs (children)
Children of `Tabs`: `Document Tabs` (the table above), `Pinned Tabs`, `Preview Tab`,
`Tool Window Tabs`.

- **Pinned Tabs**: `Show Pin button on unpinned tabs` (checked);
  `Maintain pin status if document is removed from well` (unchecked).
- **Preview Tab**: `Allow new files to be opened in the preview tab` (checked), with three
  indented children, all checked: `Preview selected files in Solution Explorer (Alt+click to
  avoid previewing)`, `Preview selected files in Find Results`,
  `Preview selected files in Navigate To`.
- **Tool Window Tabs**: `Minimum tab width` = `60`; `Maximum tab width` = `215`.

## Text Editor

Children: `File Extension`, `General` (children `Display`, `Sticky scroll`), `Advanced` (child
`Touchpad and mouse wheel scrolling sensitivity`), `Code Cleanup`, `Inlay Hints`,
`Inline Suggestions`, `Margin`, `CodeLens`, … (nodes after `Inlay Hints` were not captured:
they belong to the generic code editor, not to SQL editing).

### Text Editor ▸ File Extension
Not migrated (link `File Extension` opens the legacy dialog).

### Text Editor ▸ General
| Setting | Control | Value |
|---|---|---|
| Drag and drop text editing | check box | checked |
| Select subword on double click | check box | unchecked |
| Cut or Copy the current line without selection | check box | checked |
| Automatic delimiter highlighting | check box | checked |
| Track changes | check box | checked |
| Tracking mode (indented) | drop-down | `Git changes` |
| Auto-detect UTF-8 encoding without signature | check box | checked |
| Follow project coding conventions | check box | checked |
| Enable image hover preview | check box | checked |
| Enable spell checker | check box | unchecked |
| Enable audio cues | check box | unchecked |
| Enable mouse click to perform Go to Definition | check box | checked |
| Modifier key (indented) | drop-down | `Ctrl` |
| Open definition in peek view (indented) | check box | unchecked |

### Text Editor ▸ General ▸ Display
| Setting | Control | Value |
|---|---|---|
| Show whitespace | check box | unchecked |
| Automatically indent when word wrap is enabled | check box | checked |
| Show bidirectional text control characters | check box | checked |
| Show zero-width characters | check box | unchecked |
| Enable brace pair colorization | check box | unchecked |
| Automatically surround selections when typing quotes or brackets | check box | checked |
| Highlight current line | check box | checked |
| Show structure guide lines | check box | checked |
| Show error squiggles | check box | checked |
| Show selection matches | check box | checked |
| Line spacing | drop-down | `1.0` |
| Show editing context in the editor | check box | checked |
| ↳ Zoom Control | check box | checked |
| ↳ File health indicator | check box | checked |
| ↳ Line/Col | check box | checked |
| ↳ Selection | check box | checked |
| ↳ Selection State | check box | checked |
| ↳ Insert/Overwrite | check box | checked |
| ↳ Tab/Space | check box | checked |
| ↳ Line endings | check box | checked |
| ↳ Encoding | check box | checked |

(The nine ↳ items are the cells of the editor's bottom margin: zoom, issue indicator,
`Ln/Ch`, selection info, insert mode, `TABS`/`SPACES`, `CRLF`, encoding.)

### Text Editor ▸ General ▸ Sticky scroll
`Group the current scopes within a scrollable region of the editor window` (unchecked);
`Maximum sticky lines` = `5` (disabled; description `Sticky scroll lines will never exceed 50%
of the available viewport, regardless of this setting.`);
`When number of scopes exceeds the maximum` = `Prefer inner scopes` (disabled).

### Text Editor ▸ Advanced (first screen)
| Setting | Control | Value |
|---|---|---|
| Difference display mode | drop-down | `Whole line` |
| Difference overview margin | check box | unchecked |
| Responsive code completion | check box | checked |
| Quick Info hover delay (ms) | number box | `150` |
| Click to peek in margin | drop-down | `Single click` |
| Word Based Suggestions in files handled by TextMate grammars | check box | checked |
| TextMate parser line limit | number box | `10000` |
| Default IntelliSense completion mode | drop-down | `Automatic` |
| Allow CodeLens to displace the caret line | check box | checked |
| Show file level CodeLens indicator | check box | unchecked |
| Box selection | check box | unchecked |
| Adaptive formatting | check box | checked |
| Compress blank lines | check box | unchecked |
| Compress lines that do not have any alphanumeric characters | check box | unchecked |
| Indexing with Find in Files | check box | checked |
| Copy rich text on copy/cut | check box | checked |
| Max length (indented) | number box | `10240` |
| Auto cancel long running auxiliary operations on typing | check box | checked |

(More rows follow below the visible area; not captured.)

### Text Editor ▸ Advanced ▸ Touchpad and mouse wheel scrolling sensitivity
`Vertical scrolling sensitivity (lines per scroll)` = `3`;
`Horizontal scrolling sensitivity (characters per scroll)` = `10`;
`Fast scroll multiplier` = `5` (description `Scrolling speed multiplier when pressing Alt`);
`Middle click to scroll` checked (description `Scroll the editor view by holding down the
middle mouse button and moving the mouse`).

### Text Editor ▸ Code Cleanup / Inlay Hints
`Select a Code Cleanup profile to run on save` = `None`. `Show Inlay hints:` =
`While Pressing Alt+F1`.

## Languages ▸ Transact-SQL

`Languages` children: `Defaults`, `Csharp`, `Markdown`, `Plain Text`, `Transact-SQL`, `XML`.
`Transact-SQL` children: `General` (child `Statement Completion`), `Scroll Bars`, `Tabs`,
`IntelliSense`.

### Languages ▸ Transact-SQL ▸ General
| Setting | Control | Value |
|---|---|---|
| Enable virtual space | check box | unchecked |
| Word wrap | check box | unchecked |
| Show visual glyphs for word wrap (indented) | check box, disabled | unchecked |
| Line numbers | check box | checked |
| Enable single-click URL navigation | check box | checked |
| Show Quick Info on hover | check box | checked |
| Navigation bar | check box | checked |
| Apply Cut or Copy to blank lines when there is no selection | check box | checked |
| **Statement Completion** (sub-page) | | |
| Auto list members | check box | checked |
| Parameter information | check box | checked |

### Languages ▸ Transact-SQL ▸ Scroll Bars
| Setting | Control | Value |
|---|---|---|
| Show horizontal scroll bar | check box | checked |
| Show vertical scroll bar | check box | checked |
| Show annotations over vertical scroll bar | check box | checked |
| ↳ Show changes | check box | checked |
| ↳ Show marks | check box | checked |
| ↳ Show errors | check box | checked |
| ↳ Show caret position | check box | checked |
| Vertical scroll bar mode | drop-down | `Bar mode` |
| ↳ Show preview tooltip | check box, disabled | checked |
| ↳ Source overview width | drop-down, disabled | `Medium` |

### Languages ▸ Transact-SQL ▸ Tabs
Note at the top: `Adaptive formatting may override your custom tab settings. You can turn off
adaptive formatting under Text Editor > Advanced.`
| Setting | Control | Value |
|---|---|---|
| Indenting | drop-down | `Block` |
| Tab size | number box | `4` |
| Indent size | number box | `4` |
| Tab character | drop-down | `Keep tabs` |

### Languages ▸ Transact-SQL ▸ IntelliSense
| Setting | Control | Value | List values |
|---|---|---|---|
| Enable IntelliSense | check box | checked | |
| ↳ Underline errors | check box | checked | |
| ↳ Outline statements | check box | checked | |
| ↳ Maximum script size | drop-down | `1 MB` | `100 KB`, `500 KB`, `1 MB`, `2 MB`, `5 MB`, `Unlimited` |
| ↳ Casing for built-in function names | drop-down | `Upper case` | `Upper case`, `Lower case` |

Under the casing drop-down an info line shows `Example: DATEADD`.

## Query Execution

Tree: `Query Execution` ▸ `Analysis Server`, `SQL Server` ▸ (`General`, `Advanced`, `ANSI`,
`Live Query Statistics`).

### Query Execution ▸ Analysis Server
`Execution time-out (seconds)` = `0` (description `An execution time-out of 0 indicates an
unlimited wait (no time-out)`). Out of scope for TSDM.

### Query Execution ▸ SQL Server ▸ General
| Setting (exact label) | Control | Value | Description text |
|---|---|---|---|
| SET ROWCOUNT | number box | `0` | Specify the maximum number of rows to return before the server stops processing your query |
| SET TEXTSIZE | number box | `2147483647` | Specify the maximum size of TEXT and NTEXT data returned from a SELECT statement |
| Execution time-out (seconds) | number box | `0` | An execution time-out of 0 indicates an unlimited wait (no time-out) |
| Batch separator | text box | `GO` | Specify a word or character that can be used to separate batches |
| Open new queries in SQLCMD mode by default | check box | unchecked | |
| Include actual execution plan by default | check box | unchecked | Include actual execution plans in new T-SQL tabs by default |
| Include client statistics by default | check box | unchecked | Include client statistics in new T-SQL tabs by default |
| Include live query statistics by default | check box | unchecked | Include live query statistics in new T-SQL tabs by default |
| Prompt to save unsaved T-SQL query windows on close | check box | checked | |
| Check for open transactions before closing T-SQL query windows | check box | checked | |

### Query Execution ▸ SQL Server ▸ Advanced
| Setting (exact label) | Control | Value | Description text |
|---|---|---|---|
| SET NOCOUNT | check box | unchecked | |
| SET NOEXEC | check box | unchecked | |
| SET PARSEONLY | check box | unchecked | |
| SET CONCAT_NULL_YIELDS_NULL | check box | checked | |
| SET XACT ABORT ON | check box | unchecked | |
| SET ARITHABORT | check box | checked | |
| SET SHOWPLAN_TEXT | check box | unchecked | |
| SET STATISTICS TIME | check box | unchecked | |
| SET STATISTICS IO | check box | unchecked | |
| SET TRANSACTION ISOLATION LEVEL | drop-down | `READ COMMITTED` | |
| SET DEADLOCK PRIORITY | drop-down | `NORMAL` | |
| SET LOCK_TIMEOUT | number box | `-1` | Specifies the number of milliseconds a statement waits for a lock to be released |
| SET QUERY GOVERNOR_COST_LIMIT | number box | `0` | |
| Suppress provider message headers | check box | checked | |
| Disconnect after the query executes | check box | unchecked | |
| Show completion time | check box | checked | |
| Suppress error messages from unsupported settings | check box | unchecked | |
| Enable Parameterization for Always Encrypted | check box | unchecked | |

(Label spelling as shown: `SET XACT ABORT ON`, `SET QUERY GOVERNOR_COST_LIMIT`. The drop-down
lists were not opened.)

### Query Execution ▸ SQL Server ▸ ANSI
Caption: `These settings collectively specify some of the SQL-92 standard query execution behavior`
| Setting | Control | Value |
|---|---|---|
| SET ANSI DEFAULTS | check box | unchecked |
| ↳ SET QUOTED IDENTIFIER | check box | checked |
| ↳ SET ANSI_NULL_DFLT_ON | check box | checked |
| ↳ SET IMPLICIT_TRANSACTIONS | check box | unchecked |
| ↳ SET CURSOR_CLOSE_ON_COMMIT | check box | unchecked |
| ↳ SET ANSI_PADDING | check box | checked |
| ↳ SET ANSI_WARNINGS | check box | checked |
| ↳ SET ANSI_NULLS | check box | checked |

### Query Execution ▸ SQL Server ▸ Live Query Statistics
`Node Polling Interval` = `250` (`Polling interval for per node statistics, specified in
milliseconds`); `Compilation Polling Interval` = `500` (`Polling interval of checking for query
compilation, specified in milliseconds`).

## Query Results

Tree: `Query Results` ▸ `Analysis Server`, `SQL Server` ▸ (`General`, `Results to Grid`,
`Results to Text`, `Multiserver Results`).

### Query Results ▸ Analysis Server
`Show grids in separate tabs` (unchecked); `Play the Windows default beep when a query batch
completes` (unchecked). Out of scope for TSDM.

### Query Results ▸ SQL Server ▸ General
| Setting | Control | Value | Description text |
|---|---|---|---|
| Default destination for results | drop-down | `Results to grids` | SQL Server query results can be displayed in grid or text format, or redirected to a file |
| Query results directory | text box + `...` browse button | empty (placeholder `Example: c:\folder\subfolder`) | Default location for saving query results |
| Play the Windows default beep when a query batch completes. | check box | unchecked | |

### Query Results ▸ SQL Server ▸ Results to Grid
Caption: `Configure the default behavior for result sets displayed in grid format`
| Setting | Control | Value | Description text |
|---|---|---|---|
| Include the query in the result set | check box | unchecked | |
| Include column headers when dragging result sets | check box | unchecked | |
| Include column headers when saving the results grid | check box | unchecked | |
| Retain CR/LF on copy or save | check box | unchecked | |
| Discard results after execution | check box | unchecked | |
| Display results in a separate tab | check box | unchecked | |
| ↳ Switch to results tab after the query executes | check box, disabled | unchecked | |
| Display JSON as hyperlink | check box | checked | Display JSON in text columns as a hyperlink that will open in a new editor when clicked |
| Maximum characters retrieved Non XML Data | number box | `65535` | |
| Maximum characters retrieved XML Data | drop-down | `2 MB` | |

There is no "Include column headers when copying" row; Copy with Headers is a command.

### Query Results ▸ SQL Server ▸ Results to Text
Caption: `Specify the options for displaying the result set in text format`
| Setting | Control | Value |
|---|---|---|
| Output format | drop-down | `Column aligned` |
| ↳ Custom delimiter | text box | empty |
| ↳ Right align numeric values | check box | unchecked |
| Include column headers in the result set | check box | checked |
| Include the query in the result set | check box | unchecked |
| Scroll as results are received | check box | checked |
| Discard results after query executes | check box | unchecked |
| Display status messages in a separate tab | check box | unchecked |
| Display results in a separate tab | check box | unchecked |
| ↳ Switch to results tab after the query executes | check box, disabled | unchecked |
| Maximum number of characters displayed in each column | number box | `256` |

### Query Results ▸ SQL Server ▸ Multiserver Results
| Setting | Control | Value | Description text |
|---|---|---|---|
| Add login name to the results | check box | unchecked | Add a column with the name of the login that is producing the result row |
| Add server name to the results | check box | checked | Add a column with the name of the server that is producing the result row |
| Merge results | check box | checked | Show results from different servers in the same grid |

## SQL Formatter

Caption: `Settings for the SQL Formatter.` Children: `Alignment`, `Formatting`, `General`,
`Indentation`, `Multiline`, `New Line`, `Spacing`. Most pages start with a `Preview:` box
(`Select a setting to see examples of how its values format T-SQL.`) that shows sample code for
the focused setting.

### SQL Formatter ▸ Alignment
| Setting | Control | Value | Description |
|---|---|---|---|
| Align clause bodies | check box | checked | Align the bodies of clauses. |
| Align column definition fields | check box | checked | Align the fields of column definitions. |
| Align set clause item | check box | checked | Align the items in set clauses. |
| Clause body alignment | drop-down | `Aligned` | Align clause bodies to the clause keyword, or place them on the next line and indent. |

### SQL Formatter ▸ Formatting
| Setting | Control | Value | Description |
|---|---|---|---|
| Format on save | check box | unchecked | Format the document on save. |
| AS keyword on own line | check box | checked | Place the AS keyword on its own line. |
| Keyword casing | drop-down | `UPPERCASE` | Set the casing for keywords. |
| Built-in function casing | drop-down | `Preserve` | Set the casing for built-in function names. |
| Terminate block statements | check box | unchecked | End block statements with a semicolon. |
| Preserve comments | check box | checked | Preserve comments in the formatted SQL. |
| Comma placement | drop-down | `Trailing` | Place commas at the end of the line (trailing) or at the start of the next line (leading) in multiline lists. Leading commas use spaces for indentation. |
| Leading comma space count | number box | `1` | Set the number of spaces after a leading comma. |

(Rows below `Leading comma space count` were outside the visible area.)

### SQL Formatter ▸ General
| Setting | Control | Value | Description |
|---|---|---|---|
| SQL version | drop-down | `SQL Server 2025 (170)` | Determines the version of the T-SQL language to use. |
| SQL engine | drop-down | `All` | Selects the SQL engine flavor used to parse T-SQL. (info: `Parses syntax supported by either standalone SQL Server or Azure SQL Database.`) |

### SQL Formatter ▸ Indentation
| Setting | Control | Value | Description |
|---|---|---|---|
| Indent set clause | check box | unchecked | Indent the set clause. |
| Indentation size | number box | `4` | Set the size of indentation. |
| Indent view body | check box | unchecked | Indent the body of views. |
| Indentation mode | drop-down | `Spaces` | Choose spaces or tabs for indentation. Leading commas always use spaces. |

### SQL Formatter ▸ Multiline (first screen; all checked)
`Multiline insert sources list`, `Multiline insert targets list`, `Multiline select elements
list`, `Multiline set clause items`, `Multiline view columns list`, `Multiline where predicates
list`, `Multiline GROUP BY elements list`, `Multiline HAVING predicates list`,
`Multiline ORDER BY elements list`, `Multiline PARTITION BY elements list`, … (more below).
Each has a description of the form `Format the <x> list as multiline.`

### SQL Formatter ▸ New Line (first screen)
| Setting | Value |
|---|---|
| New line before closing parenthesis in multiline list | checked |
| New line before from clause | checked |
| New line before group by clause | checked |
| New line before having clause | checked |
| New line before join clause | checked |
| New line after JOIN keyword | checked |
| New line before ON clause | checked |
| New line before offset clause | checked |
| New line before opening parenthesis in multiline list | unchecked |
| New line before order by clause | checked |
| … (more below) | |

### SQL Formatter ▸ Spacing
`Space between data type and parameters` (checked; `Insert a space between data type and
parameters.`); `Space between parameters in data type` (checked; `Insert a space between
parameters in data type.`).

## SQL Server Always On ▸ Dashboard
`Turn on automatic refresh` (checked); `Refresh interval (in seconds)` = `30`;
`Number of connections retries` = `65535`; `Enable user-defined Always On policy` (unchecked).
Out of scope for TSDM.

## SQL Server Object Explorer

Children: `Commands` ▸ (`Audit Log Viewer Options`, `Connection Security`, `Drag/Drop`,
`PowerShell Options`, `Rename Options`, `Table and View Options`, …), then further nodes
(see below).

### SQL Server Object Explorer ▸ Commands ▸ Audit Log Viewer Options
`Value for Select Top <n> Audit records command` = `1000` (`Specifies the number of returned
rows from a server audit on the log viewer. Specifying a value of 0 returns all rows`).

### … ▸ Commands ▸ Connection Security
`Trust server certificate for imported connections` = `Prompt` (values named in the description:
`Never`, `Prompt`, `Always`).

### … ▸ Commands ▸ Drag/Drop
| Setting | Value | Description |
|---|---|---|
| Prepend dragged object name with schema and period | checked | When dragging object names from the Object Explorer tree, include the schema in the name |
| Surround object names with brackets when dragged | checked | When dragging object names from the Object Explorer tree, bracket-escape the names. Names with spaces or closing square brackets will always be escaped regardless of this setting |

### … ▸ Commands ▸ PowerShell Options
`Additional parameters when importing the SQLServer module` (empty);
`Execution policy to use` = `RemoteSigned`; `Path to the PowerShell instance to invoke` (empty,
placeholder `Example: C:\Program Files\PowerShell\7\pwsh.exe`, `...` button);
`Skip check on minimum required version of the module` (unchecked). Out of scope for TSDM.

### … ▸ Commands ▸ Rename Options
`Prompt to confirm the renaming of schema objects` (checked; `When true, an attempt to rename a
database using the Object Explorer tree node will prompt for confirmation unless using the
context menu`).

### … ▸ Commands ▸ Table and View Options
| Setting | Value | Description |
|---|---|---|
| Value for Edit Top <n> Rows command | `200` | Specifies the number of returned rows using the TOP clause for the Edit command. Specifying a value of 0 returns all rows |
| Value for Select Top <n> Rows command | `1000` | Specifies the number of returned rows using the TOP clause for the Select command. Specifying a value of 0 returns all rows |

### … ▸ Commands ▸ Task Dialogs
`Remember task dialog position` (unchecked; `Remember the position of a task dialog or property
sheet when it closes. When it reopens, restore it to the remembered position`).

### SQL Server Object Explorer ▸ General
| Setting | Value | Description |
|---|---|---|
| Group objects by Schema | unchecked | Sets the default Object Explorer grouping behavior. When enabled, database objects are organized under their owning schema. |
| Hide system objects in Object Explorer | unchecked | |

### SQL Server Object Explorer ▸ Scripting ▸ General scripting options
| Setting | Value | Description |
|---|---|---|
| Delimit individual statements | checked | Separate individual Transact-SQL statements by using the batch separator |
| Include descriptive headers | checked | Prefix scripts with a descriptive comment |
| Include enabling VarDecimal compression | unchecked | Whether to script enabling VarDecimal compression |
| Include scripting parameters header | unchecked | Prefix scripts with information about the scripting parameters used |
| Script change tracking | unchecked | Include Change Tracking information |
| Script full-text catalogs | unchecked | Include scripts for full-text catalogs |
| Script USE <database> | checked | Include database context in generated scripts |

### … ▸ Scripting ▸ Object scripting options
| Setting | Value | Description |
|---|---|---|
| Check for object existence | unchecked | Check that an object with the given name exists before dropping or altering or that an object with the given name does not exist before creating |
| Generate script for dependent objects | unchecked | Include scripts for all dependent objects |
| Schema qualify object names | checked | Prefix object names with the object schema |
| Script Data Compression Options | checked | Include data compression options |
| Script extended properties | checked | Include scripts to set extended properties |
| Script owner | unchecked | Include scripts to set owner |
| Script permissions | unchecked | Include scripts to set permissions |
| Script XML Compression Options | checked | Include XML compression options |

### … ▸ Scripting ▸ Table and view options
| Setting | Value | Description |
|---|---|---|
| Convert user-defined data types to base types | unchecked | Convert user-defined data types to their base types |
| Generate SET ANSI PADDING commands | unchecked | Enclose CREATE TABLE statements in SET ANSI PADDING commands |
| Include collation | unchecked | Include collation in column definitions |
| Include DRI System Names | unchecked | Whether the system-generated constraint names that are used to enforce declarative referential integrity are included in the script |
| Include IDENTITY property | checked | Include definitions for IDENTITY seed and IDENTITY increment |
| Schema qualify foreign key references | checked | Schema qualify table references for foreign key constraints |
| Script bound defaults and rules | unchecked | Include sp_bindefault and sp_bindrule binding stored procedure calls |
| Script CHECK constraints | checked | Include CHECK constraints |
| Script defaults | checked | Include column default values |
| Script file groups | checked | Specify the ON <filegroup> clause for table definitions |
| Script foreign keys | checked | Include scripts for FOREIGN KEY constraints |
| Script full-text indexes | unchecked | Include scripts for full-text indexes |
| Script indexes | unchecked | Include scripts for indexes, excluding full-text indexes |
| Script partition schemes | checked | Include scripts for table partitioning schemes |
| Script primary keys | checked | Include PRIMARY KEY constraints |
| Script statistics | unchecked | Include scripts for user defined statistics |
| Script triggers | unchecked | Include triggers |
| Script unique keys | checked | Include UNIQUE constraints |
| Script view columns | checked | Declare view columns in view headers |

### … ▸ Scripting ▸ Version options
| Setting | Control | Value | Description |
|---|---|---|---|
| Match script settings to source | check box | checked | Match script settings to source |
| ↳ Script for database engine type | drop-down, disabled | `Standalone SQL Server` | The database engine type of SQL Server for which the script will be generated |
| ↳ Script for database engine edition | drop-down, disabled | `Microsoft SQL Server Standard Edition` | The database engine edition for which the script will be generated |
| ↳ Script for server version | drop-down, disabled | `SQL Server 2025` | The version of SQL Server for which the script will be generated |

## XEvent Profiler
| Setting | Value | Description |
|---|---|---|
| Stop session when the viewer is closed | checked | When true, stop the extended events session on the server when the viewer window is closed. Note that if other users are watching the same session they will be interrupted. |
| Toolbar commands stop and restart the session | checked | When true, the Start and Stop Data Feed commands will start or stop the session on the server |

## Preview Features (first screen)
Caption: `The following preview features are available for you to try. Your feedback will help
us to both make them better and decide whether to include them in the next version of the
product`. A list of check boxes with descriptions (`Memory optimization in managed projects`,
`Load projects faster (some features may be delayed)`, `Copy and Trim Indentation`,
`Use faster TextMate grammar matching`, `Copy only description from Error List`, `Git Agent`,
`Bypass Git source control provider handling of read-only files`,
`View pull requests for a Git repository`, `Proxy configuration as a setting`,
`Enable JavaScript/TypeScript Native Language Service`, `Merge: Result View`, `Hot Exit`,
`Simplify window layout management`, …). Out of scope for TSDM.

## Connection Dialog
| Setting | Control | Value | Description |
|---|---|---|---|
| Connection Experience | drop-down | `Modern` | Preferred connection experience |
| Layout | drop-down | `Vertical` | Specifies the layout orientation for the connection dialog |
| Automatically select the most recent connection | check box | checked | Whether to automatically select the most recent connection when connection dialog launches |

## Designers

Children: `Analysis Services Designers` (not migrated; links `General`, `Data Mining Viewers`),
`Table and Database Designers` ▸ (`Diagram Options`, `Table Options`).

### Designers ▸ Table and Database Designers ▸ Diagram Options
`Default table view` = `Column Names` (drop-down); `Launch Add Table Dialog on New Diagram`
(checked).

### Designers ▸ Table and Database Designers ▸ Table Options
| Setting | Control | Value |
|---|---|---|
| Override connection string time-out value for table designer updates | check box | checked |
| ↳ Transaction time-out after (seconds) | number box | `30` |
| Auto generate change scripts | check box | unchecked |
| Warn on null primary keys | check box | unchecked |
| Warn about difference detection | check box | checked |
| Warn about tables affected | check box | checked |
| Prevent saving changes that require table re-creation | check box | checked |

## Output Window
| Setting | Control | Value | Description |
|---|---|---|---|
| Object Explorer | check box | checked | Include object explorer logging in the output window |
| SQL Client | check box | unchecked | Include SQL Client logging in the output window |
| Microsoft Entra Interactive authentication | check box | unchecked | Include AAD logging in the output window |
| Azure REST API | check box | unchecked | Include Azure REST API logging in the output window |
| SQL Management Objects (SMO) | drop-down | `None` | Include traces from the SQL Management Objects components. They relate to schema object enumeration and T-SQL script generation. |
| SQL Parser | drop-down | `None` | Include traces from the SQL Parser library used for Intellisense |

## Not captured
`Projects and Solutions`, `Azure Services`, `GitHub`, `Network`, `NuGet Package Manager`,
`Source Control`, `Languages` ▸ `Defaults` / `Csharp` / `Markdown` / `Plain Text` / `XML`, and
the Text Editor nodes after `Inlay Hints`: none of them concerns TSDM's scope.

## Query Options dialog (Query ▸ Query Options...)

### D-QUERYOPTIONS — frame
Screenshots: research/captures/D-QUERYOPTIONS-1.png (default size), D-QUERYOPTIONS-GENERAL.png …
D-QUERYOPTIONS-MULTI.png (enlarged) (local only)
Classic modal dialog, title `Query Options`, close button only, resizable (grip at the bottom
right). Default size ≈ 637×402; at that size the right part of the page is cut and a
horizontal scroll bar appears inside the page area. It applies to the current query window only.

```
+ Query Options ------------------------------------------------ [x] +
| +----------------+  <page content>                                  |
| | - Execution    |                                                  |
| |     General    |                                                  |
| |     Advanced   |                                                  |
| |     ANSI       |                                                  |
| | - Results      |                                                  |
| |     Grid       |                                                  |
| |     Text       |                                                  |
| |     Multiserver|                                  [Reset to Default]
| +----------------+ ------------------------------------------------ |
|                                         [ OK ] [ Cancel ] [ Help ]  |
+---------------------------------------------------------------------+
```

Tree (≈ 157 px wide, tree lines and +/- boxes): `Execution` ▸ `General`, `Advanced`, `ANSI`;
`Results` ▸ `Grid`, `Text`, `Multiserver`. Opens on Execution ▸ General.
Buttons: `Reset to Default` (bottom right of the page area, above a rule), `OK` (default),
`Cancel`, `Help`.

### Execution ▸ General
| # | Control | Type | Label / caption (exact) | Default |
|---|---------|------|-------------------------|---------|
| 1 | caption | label | `Specify the maximum number of rows to return before the server stops processing your query.` | |
| 2 | SET ROWCOUNT | spin box | `SET ROWCOUNT:` | `0` |
| 3 | caption | label | `Specify the maximum size of text and ntext data returned from a SELECT statement.` | |
| 4 | SET TEXTSIZE | spin box + unit | `SET TEXTSIZE:` … `bytes` | `2147483647` |
| 5 | caption | label | `An execution time-out of 0 indicates an unlimited wait (no time-out).` | |
| 6 | Execution time-out | spin box + unit | `Execution time-out:` … `seconds` | `0` |
| 7 | caption | label | `Specify a word or character that can be used to separate batches.` | |
| 8 | Batch separator | text box | `Batch separator:` | `GO` |
| 9 | check box | | `Check for open transactions before closing T-SQL query windows` | checked |

### Execution ▸ Advanced
Caption: `Specify the advanced execution settings.` Check boxes in two columns:
| Left column | Default | Right column | Default |
|---|---|---|---|
| SET NOCOUNT | unchecked | SET ARITHABORT | checked |
| SET NOEXEC | unchecked | SET SHOWPLAN_TEXT | unchecked |
| SET PARSEONLY | unchecked | SET STATISTICS TIME | unchecked |
| SET CONCAT_NULL_YIELDS_NULL | checked | SET STATISTICS IO | unchecked |
| SET XACT_ABORT ON | unchecked | | |

Then, one per row:
| Label (exact) | Type | Default |
|---|---|---|
| SET TRANSACTION ISOLATION LEVEL: | drop-down | `READ COMMITTED` |
| SET DEADLOCK_PRIORITY: | drop-down | `NORMAL` |
| SET LOCK TIMEOUT: | spin box + `milliseconds` | `-1` |
| SET QUERY_GOVERNOR_COST_LIMIT: | spin box | `0` |
| Suppress provider message headers | check box | checked |
| Disconnect after the query executes | check box | unchecked |
| Show completion time | check box | checked |
| Suppress error messages from unsupported settings | check box | unchecked |
| Enable Parameterization for Always Encrypted | check box | unchecked |

### Execution ▸ ANSI
Caption: `These settings collectively specify some of the SQL-92 standard query execution behavior.`
`SET ANSI_DEFAULTS` (unchecked) on its own row; below it, indented, two columns:
left `SET QUOTED_IDENTIFIER` (checked), `SET ANSI_NULL_DFLT_ON` (checked),
`SET IMPLICIT_TRANSACTIONS` (unchecked), `SET CURSOR_CLOSE_ON_COMMIT` (unchecked);
right `SET ANSI_PADDING` (checked), `SET ANSI_WARNINGS` (checked), `SET ANSI_NULLS` (checked).

### Results ▸ Grid
Caption: `Specify the options for displaying the result set in grid format.`
| Label (exact) | Type | Default |
|---|---|---|
| Include the query in the result set | check box | unchecked |
| Include column headers when dragging result sets | check box | unchecked |
| Retain CR/LF on copy or save | check box | unchecked |
| Discard results after execution | check box | unchecked |
| Display results in a separate tab | check box | unchecked |
| ↳ Switch to results tab after the query executes | check box, disabled | unchecked |
| Display JSON in text columns as Hyperlink | check box | checked |
| group `Maximum Characters Retrieved` | | |
| Non XML data: | spin box | `65535` |
| XML data: | drop-down | `2 MB` |

(No "Include column headers when saving the results grid" row here; that one exists only in
Options.)

### Results ▸ Text
| Label (exact) | Type | Default |
|---|---|---|
| Output format: | drop-down (right-aligned) | `Column aligned` |
| Custom delimiter: | text box, disabled | empty |
| Include column headers in the result set | check box | checked |
| Include the query in the result set | check box | unchecked |
| Scroll as results are received | check box | checked |
| Right align numeric values | check box | unchecked |
| Discard results after query executes | check box | unchecked |
| Display status messages in a separate tab | check box | unchecked |
| Display results in a separate tab | check box | unchecked |
| ↳ Switch to results tab after the query executes | check box, disabled | unchecked |
| Maximum number of characters displayed in each column: | spin box (right-aligned) | `256` |

### Results ▸ Multiserver
A property grid (no `Reset to Default` button on this page) with one category `Misc`:
`InsertLoginNameColumn` = `False`, `InsertServerNameColumn` = `True`, `MergeResults` = `True`;
a description pane below shows the selected item's name.
