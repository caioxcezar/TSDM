# Backlog

Proposed issues, grouped by epic. Nothing here has been created on GitHub.

- **#** is a local key used only for the "Depends on" column; replace with real issue numbers
  when creating them.
- **Size**: S ≈ half a day, M ≈ one day, L ≈ two days. Nothing is larger than L; bigger work was
  split.
- **Priority**: must / should / could, taken from the spec.
- Each issue should link its spec and copy the relevant acceptance criteria from it.
- Issues assume two foundations exist that are not UI specs: an application skeleton with a UI
  toolkit, and a database driver layer (connect, execute, cancel, streaming rows, messages).
  They are listed first as `F-` items because everything depends on them.

## Epic 0: Foundations

| # | Issue title | Spec ID(s) | Phase | Priority | Depends on | Size |
| --- | --- | --- | --- | --- | --- | --- |
| F-01 | Choose UI toolkit, language and driver stack; record the decision — done, see ADR-0001 | SH-001, DLG-001 | 1 | must | — | M |
| F-02 | Application skeleton: process start, single main window, logging, XDG paths | SH-001 | 1 | must | F-01 | M |
| F-03 | Settings store (`settings.json`, defaults, unknown-key preservation, corrupt-file recovery) | DLG-010 | 1 | must | F-02 | M |
| F-04 | Open and close SqlClient connections with typed certificate failures, encryption options and timeouts | DLG-001 | 1 | must | F-01 | M |
| F-05 | Stream SqlClient result sets, messages and counts in fixture order and verify typed display values | QE-003 | 1 | must | F-04 | L |
| F-06 | Cancel SqlCommand, enforce timeout, detect connection loss and verify session health before reuse | QE-003 | 1 | must | F-05 | M |
| F-07 | Command registry: named commands, enabled state, scopes | SH-002, SH-007 | 1 | must | F-02 | M |
| F-08 | Original icon set, first pass (placeholder glyphs for every key in OE-003) | OE-003 | 1 | must | F-01 | M |
| F-09 | Test rig: containerized engine instance and UI test harness in CI | — | 1 | must | F-04 | L |
| F-10 | ~~Compare ODBC Driver 18 cancellation, Strict TLS and batch diagnostics against the F-01 fixture~~ — retired by ADR-0001 | QE-003, DLG-001 | 1 | must | F-01 | L |
| F-11 | <a id="f-11"></a>Prove SqlClient integrated login from an existing Kerberos ticket on a properly joined server | DLG-001 | 1 | must | F-09 | L |
| F-12 | Integrate AvaloniaEdit highlighting, caret geometry and large-document latency checks | QE-002 | 1 | must | F-01 | M |
| F-13 | Integrate Dock.Avalonia layout persistence, migration, auto-hide and focus restoration | SH-006 | 1 | must | F-02 | M |
| F-14 | Register an Entra public client and verify loopback PKCE against Azure SQL | DLG-001 | 1 | should | F-04 | M |
| F-15 | Package a self-contained Linux publish with ICU as AppImage or Flatpak and test scaling, external clipboard and Orca | SH-001, RS-002 | 1 | must | F-02 | M |
| F-16 | <a id="f-16"></a>Verify native Wayland AT-SPI registration, named Execute and expandable Object Explorer item, then confirm Orca focus speech | SH-001, OE-001 | 1 | must | F-02 | M |
| F-17 | <a id="f-17"></a>Verify Hyprland drag targets and edge tabs with managed Dock windows, including redock and restart | SH-006 | 1 | must | F-13 | M |
| F-18 | <a id="f-18"></a>Fix native-Wayland unpin refresh and report upstream with a minimal repro | SH-006 | 1 | must | F-13 | M |
| F-19 | <a id="f-19"></a>Register and test floating tool hosts across monitors, re-dock and restore focus on both backends | SH-006 | 1 | must | F-13 | M |
| F-20 | <a id="f-20"></a>Verify IME preedit, commit and cancel on both backends and dead keys on XWayland | QE-002 | 1 | must | F-12 | M |
| F-21 | <a id="f-21"></a>Test Strict TLS trusted and rejected chains on SQL Server 2025 and pin the SQL Server 2022 Linux limitation | DLG-001 | 1 | must | F-09 | M |
| F-22 | <a id="f-22"></a>Evaluate ScriptDom and Microsoft.SqlServer.Management.SqlParser for IntelliSense, Q-09 GO handling and formatter coverage, with redistribution licenses and Linux runtime tests | QE-003, QE-004, P2-018 | 1 | must | F-01 | M |
| F-23 | <a id="f-23"></a>Adopt SMO for scripting and replay representative object families and option combinations on Linux | OE-006, DLG-009 | 1 | must | F-05 | M |
| F-24 | <a id="f-24"></a>Visual theme foundation: modern VS-style shell theme (Fluent base, shared light/dark resources, typography, control styles) | SH-001, SH-006, QE-002, RS-001 | 1 | must | F-02 | L |
| F-25 | <a id="f-25"></a>Localization foundation: resx string resources, runtime UI-language switching, culture-aware formatting and RTL | SH-001, DLG-010, RS-001 | 1 | must | F-02, F-03, F-07 | L |
| F-26 | <a id="f-26"></a>Run the editor latency check in an isolated CI step | QE-002 | 1 | must | F-12 | S |
| F-27 | <a id="f-27"></a>Stop native-Wayland key repeat when a modal dialog opens and report upstream with a minimal repro | SH-007 | 1 | must | F-02 | M |
| F-28 | Windows: start without a console window while keeping --help and startup errors in a terminal | SH-001 | 1 | could | F-02 | S |

## Epic 1: Shell

| # | Issue title | Spec ID(s) | Phase | Priority | Depends on | Size |
| --- | --- | --- | --- | --- | --- | --- |
| S-01 | Main window frame: title rules, size/position persistence | SH-001 | 1 | must | F-02, F-03 | M |
| S-02 | Menu bar with File, Edit, View, Tools, Window, Help wired to the command registry | SH-002 | 1 | must | F-07 | L |
| S-03 | Query menu: dynamic visibility and items | SH-002 | 1 | must | S-02, Q-01 | S |
| S-04 | Recent Files list with missing-file handling | SH-002 | 1 | should | S-02, Q-04 | S |
| S-05 | Window menu: document list, Windows... dialog | SH-002 | 1 | should | S-02, S-12 | M |
| S-06 | Help menu (v22 items incl. Close Idle SQL Connections, Clear Entra ID Token Cache) and About box with Copy Info | SH-002 | 1 | should | S-02 | M |
| S-07 | Toolbar container: rows, grips, overflow chevron, visibility menu | SH-001, SH-003 | 1 | must | S-01 | M |
| S-08 | Standard toolbar (v22 button set, overflow) and enabled states | SH-003 | 1 | must | S-07, F-07 | M |
| S-09 | Feature search box in the menu-bar row | SH-001 | 1 | could | S-02 | M |
| S-10 | Application status bar: state text, notifications panel, Show status bar setting | SH-005 | 1 | must | S-01 | M |
| S-11 | Host Dock.Avalonia tool windows, map View commands and restore tool identity | SH-006 | 1 | must | S-01, F-13 | M |
| S-12 | Document well: tabs, activate, close, modified marker, active-files drop-down | SH-006 | 1 | must | S-01 | L |
| S-13 | Auto-hide tool windows and Auto Hide All | SH-006 | 1 | must | S-11 | M |
| S-14 | Drag to re-dock with dock guides and preview | SH-006 | 1 | must | S-11 | L |
| S-15 | Floating tool and document windows | SH-006 | 1 | should | S-14 | M |
| S-16 | Tab groups: new horizontal/vertical, move between groups | SH-006 | 1 | should | S-12 | M |
| S-17 | Tab context menu, pin tab, Copy Full Path, Open Containing Folder | SH-006 | 1 | should | S-12 | M |
| S-18 | Layout persistence and Reset Window Layout | SH-006 | 1 | must | S-11, S-12, F-03 | M |
| S-19 | Ctrl+Tab navigator overlay | SH-006 | 1 | should | S-12 | M |
| S-20 | Full screen toggle | SH-001, SH-006 | 1 | should | S-01 | S |
| S-21 | Key binding engine: scopes, two-step chords, status messages | SH-007 | 1 | must | F-07 | L |
| S-22 | Default key map tables 7.1–7.5 and 7.9 | SH-007 | 1 | must | S-21 | M |
| S-23 | Query shortcuts (Alt+F1, Ctrl+0–9) | SH-007 | 1 | should | S-21, Q-10 | S |
| S-24 | Property grid control (categorized/alphabetical, description pane, editors) | SH-008 | 1 | must | F-01 | L |
| S-25 | Properties window for the current query connection | SH-008 | 1 | should | S-24, S-11, Q-13 | M |
| S-26 | Startup options and startup flow | SH-001 | 1 | must | S-01, C-01, F-03 | S |
| S-27 | Command-line arguments and opening files at startup | SH-001 | 1 | should | S-01, Q-04 | S |
| S-28 | Themes: Tools ▸ Theme menu (Light, Dark, Use system setting) and Editor Appearance | SH-001, SH-002 | 1 | should | S-01, S-02, F-24 | M |
| S-29 | Close flow: combined save prompt and transaction check on exit | SH-001 | 1 | must | Q-05, Q-12 | S |
| S-30 | Output window with channel selector | SH-002, DLG-010 | 1 | should | S-11 | M |
| S-31 | `.desktop` file and MIME registration for `.sql` / `.sqlplan` | SH-001 | 1 | should | S-27 | S |
| S-32 | Presenter mode (View ▸ Presenter Mode, Ctrl+Shift+F5) | SH-001, SH-002 | 1 | could | S-28 | S |
| S-33 | Tab context menu v22 items and Ctrl+W close rule | SH-006, SH-007 | 1 | should | S-17, S-21 | S |
| S-34 | Window menu pane commands: Next Pane, Previous Pane, Show Results Pane, Restore Closed Tab | SH-002, SH-006 | 1 | should | S-05, Q-17 | S |
| S-35 | Named window layouts: Save, Apply, Manage Window Layouts | SH-002, SH-006 | 1 | could | S-18 | M |
| S-36 | Additional color themes from the Theme menu | SH-001 | 1 | should | F-24, S-28 | M |
| S-37 | Windows: Open Containing Folder reveals the file in Explorer | SH-006, SH-003 | 1 | could | S-17 | S |
| S-39 | Draw the main window title bar with minimize, maximize and close buttons | SH-001 | 1 | could | F-24 | M |
| S-40 | About: state the license and open an offline copy of it | SH-002 | 1 | should | S-06 | S |
| S-41 | Language picker in Options | DLG-010 | 1 | should | F-25, D-19 | S |

## Epic 2: Connection

| # | Issue title | Spec ID(s) | Phase | Priority | Depends on | Size |
| --- | --- | --- | --- | --- | --- | --- |
| C-01 | Connect dialog: collapsed Login form with SQL login authentication | DLG-001 | 1 | must | F-04 | L |
| C-02 | Encryption, Trust server certificate, Host name in certificate | DLG-001 | 1 | must | C-01 | M |
| C-03 | Connect flow: validation, progress, cancel, error box, certificate retry | DLG-001, DLG-002 | 1 | must | C-01, D-03 | M |
| C-04 | Server MRU with per-server recall and Delete-key removal | DLG-001 | 1 | must | C-01, F-03 | M |
| C-05 | Remember password via Secret Service keyring | DLG-001 | 1 | must | C-01 | M |
| C-06 | Options expander and Connection Properties tab (database, timeouts, packet size, Reset All) | DLG-001 | 1 | must | C-01 | M |
| C-07 | Custom status bar color selection | DLG-001, QE-007 | 1 | should | C-06 | S |
| C-08 | Additional Connection Parameters tab | DLG-001 | 1 | should | C-06 | S |
| C-09 | Kerberos authentication via `kinit` ticket cache | DLG-001 | 1 | must | C-01 | L |
| C-10 | Change-password flow for expired or must-change logins | DLG-001 | 1 | should | C-03 | S |
| C-11 | Browse server for database | DLG-001 | 1 | could | C-06 | S |
| C-12 | Always Encrypted tab | DLG-001 | 1 | could | C-06 | M |
| C-13 | Entra interactive (MFA) sign-in: browser and device code, token cache | DLG-001 | 1 | should | C-01 | L |
| C-15 | Untrusted-certificate prompt with Trust and retry | DLG-001 | 1 | should | C-03 | S |
| C-16 | Explain a Strict (TDS 8.0) refusal by the server in the connection error | DLG-001 | 1 | should | C-03, F-21 | S |
| C-17 | Windows: remember connection passwords in the Windows Credential Manager | DLG-001 | 1 | could | C-05 | M |
| C-18 | Windows: sign in with the Windows account (SSPI) instead of failing the Kerberos ticket check | DLG-001 | 1 | could | C-09 | M |

## Epic 3: Object Explorer

| # | Issue title | Spec ID(s) | Phase | Priority | Depends on | Size |
| --- | --- | --- | --- | --- | --- | --- |
| O-01 | Object Explorer window, toolbar, server root node, connect/disconnect | OE-001 | 1 | must | S-11, C-03 | M |
| O-02 | Lazy-load tree children, retain the expander until completion, discard stale loads after Stop or Refresh | OE-001 | 1 | must | O-01 | L |
| O-03 | Databases folder: system databases, snapshots, state suffixes | OE-002 | 1 | must | O-02 | M |
| O-04 | Tables and Views folders with system subfolders | OE-002 | 1 | must | O-03 | M |
| O-05 | Table children: Columns (with PK/FK/type text), Keys, Constraints | OE-002 | 1 | must | O-04 | M |
| O-06 | Table children: Triggers, Indexes, Statistics | OE-002 | 1 | must | O-04 | M |
| O-07 | Programmability: procedures, functions, parameters | OE-002 | 1 | must | O-03 | M |
| O-08 | Programmability: types, sequences, database triggers, static system lists | OE-002 | 1 | should | O-07 | M |
| O-09 | Database Security (users, roles, schemas), Synonyms, Storage | OE-002 | 1 | must | O-03 | M |
| O-10 | Server Security (logins, server roles, credentials) | OE-002 | 1 | must | O-02 | S |
| O-11 | Server Objects and Management (XEvent sessions, error logs) | OE-002 | 1 | should | O-02 | M |
| O-12 | Icon mapping with state badges | OE-003 | 1 | must | O-03, F-08 | M |
| O-13 | Final icon artwork, light/dark, HiDPI | OE-003 | 1 | should | O-12, F-24 | L |
| O-14 | Context menu framework and menus for server, Databases, database | OE-004 | 1 | must | O-03, F-07 | M |
| O-15 | Context menus for table, view and table child nodes | OE-004 | 1 | must | O-14, O-05 | M |
| O-16 | Context menus for programmability and security nodes | OE-004 | 1 | must | O-14, O-07, O-09 | M |
| O-17 | In-place rename with confirmation option | OE-004 | 1 | should | O-14 | M |
| O-18 | New-object templates opened in a query editor | OE-004, OE-006 | 1 | should | O-14, Q-01 | M |
| O-19 | View Dependencies dialog | OE-004 | 1 | should | O-15 | M |
| O-20 | Index and trigger actions (rebuild, reorganize, disable, enable) | OE-004 | 1 | should | O-15 | S |
| O-21 | Take Offline / Bring Online | OE-004 | 1 | should | O-14 | S |
| O-22 | Execute Stored Procedure dialog | OE-004 | 1 | should | O-16, Q-10 | M |
| O-23 | Error log viewer tab | OE-002, OE-004 | 1 | should | O-11, S-12 | M |
| O-24 | Filter Settings dialog and filtered folder state (Name, Schema) | OE-005 | 1 | must | O-04 | M |
| O-25 | Filter: remaining operators, Owner and Creation Date | OE-005 | 1 | should | O-24 | S |
| O-26 | Map TSDM scripting options to SMO, including headers, USE and batch boundaries | OE-006 | 1 | must | F-05, F-03, F-23 | M |
| O-27 | Replay SMO table definitions and compare columns, identity, defaults, PK and checks | OE-006 | 1 | must | O-26 | M |
| O-28 | Replay SMO indexes, foreign keys, triggers and extended properties | OE-006 | 1 | must | O-27 | M |
| O-29 | Map module actions to SMO and replay CREATE/ALTER/DROP by object family | OE-006 | 1 | must | O-26 | S |
| O-30 | Generate DML and EXECUTE templates from SMO metadata | OE-006 | 1 | must | O-26 | M |
| O-31 | Verify SMO scripts for databases, logins, users, roles and schemas | OE-006 | 1 | must | O-26 | M |
| O-32 | Map remaining object families and replay supported SMO output | OE-006 | 1 | should | O-26 | M |
| O-33 | Route SMO output from Script As menus to editor, file and clipboard | OE-006 | 1 | must | O-27, O-29, O-30, Q-01 | S |
| O-34 | Select Top n Rows command | OE-007 | 1 | must | O-15, Q-10 | S |
| O-35 | Edit Top n Rows: read-only grid tab with navigation strip | OE-007 | 1 | should | O-15, R-01 | M |
| O-36 | Edit Top n Rows: cell editing, row commit, NULL entry | OE-007 | 1 | should | O-35 | L |
| O-37 | Edit Top n Rows: insert and delete rows, keyless-table safety | OE-007 | 1 | should | O-36 | M |
| O-38 | Drag object names into the editor | OE-001 | 1 | should | O-04, Q-02 | S |
| O-39 | Hide system objects option | OE-001, DLG-010 | 1 | should | O-04, D-20 | S |
| O-40 | Object Explorer Details: tab, list, navigation, sync with tree | OE-008 | 1 | should | O-04, S-12 | L |
| O-41 | OED: column chooser, sorting, persistence | OE-008 | 1 | should | O-40 | M |
| O-42 | OED: property pane with copy commands | OE-008 | 1 | should | O-40 | M |
| O-43 | OED: multi-select Script As and Delete | OE-008 | 1 | should | O-40, O-33, D-22 | M |
| O-44 | OED: object search | OE-008 | 1 | could | O-40 | M |
| O-45 | Group by schema toggle and default setting | OE-001, OE-002 | 1 | should | O-04 | M |
| O-47 | Minimum engine version check and banner (14.x) | OE-002 | 1 | must | O-01 | S |
| O-46 | Object Explorer query logging to the Output window | OE-001 | 1 | could | O-02, S-30 | S |

## Epic 4: Query Editor

| # | Issue title | Spec ID(s) | Phase | Priority | Depends on | Size |
| --- | --- | --- | --- | --- | --- | --- |
| Q-01 | Query editor document: layout, tab title, numbering, new query | QE-001 | 1 | must | S-12, C-03 | M |
| Q-02 | Integrate AvaloniaEdit document, caret, selection, undo and margins | QE-002 | 1 | must | F-12 | M |
| Q-03 | T-SQL tokenizer and default colors | QE-002 | 1 | must | Q-02 | L |
| Q-04 | Open and save files with encoding and line-ending detection | QE-001 | 1 | must | Q-01 | M |
| Q-05 | Save prompts, Advanced Save Options, external-change reload | QE-001 | 1 | must | Q-04 | M |
| Q-06 | Editor context menu | QE-001 | 1 | must | Q-01, F-07 | S |
| Q-07 | Comment, uncomment, indent, outdent, change case | QE-002 | 1 | must | Q-02 | S |
| Q-08 | Line numbers, word wrap, white space, zoom, go to line | QE-002 | 1 | must | Q-02 | M |
| Q-09 | Batch splitter (separator, `GO n`, literals and comments, line offsets) | QE-003 | 1 | must | F-22 | M |
| Q-10 | Execute flow: selection vs. whole text, state changes, streaming | QE-003 | 1 | must | Q-01, Q-09, F-05 | L |
| Q-11 | Cancel and time out executions, discard late output after cancel, supersession or tab close | QE-003 | 1 | must | Q-10, F-06 | S |
| Q-12 | Parse; open-transaction check on close | QE-003, QE-001 | 1 | must | Q-10 | S |
| Q-13 | Per-editor connection: connect, disconnect, change, disconnect all | QE-005 | 1 | must | Q-01, C-03 | M |
| Q-14 | Available Databases selector and database-change tracking | QE-005, SH-004 | 1 | must | Q-13 | M |
| Q-15 | SQL Editor toolbar | SH-004 | 1 | must | S-07, Q-10, Q-14 | M |
| Q-16 | Editor status bar with color coding | QE-007 | 1 | must | Q-10, C-07 | M |
| Q-17 | Results pane container: tabs, splitter, show/hide, destinations | QE-006 | 1 | must | Q-10 | M |
| Q-18 | Profile the virtualized grid on deployment hardware and bound memory with a disk-backed row store | QE-006 | 1 | must | F-05 | L |
| Q-19 | Query Options dialog: Execution ▸ General and session SET application | QE-008 | 1 | must | Q-13 | M |
| Q-20 | Query Options: Advanced and ANSI pages | QE-008 | 1 | must | Q-19 | M |
| Q-21 | Query Options: Results ▸ Grid and Text pages | QE-008 | 1 | should | Q-19, R-01 | M |
| Q-22 | Outlining regions | QE-002 | 1 | should | Q-03 | M |
| Q-23 | Brace and keyword-pair matching | QE-002 | 1 | must | Q-03 | S |
| Q-24 | Bookmarks and Bookmarks window | QE-002 | 1 | should | Q-02 | M |
| Q-25 | Integrate rectangular selection, multiline editing and rectangular clipboard copy in AvaloniaEdit | QE-002 | 1 | should | Q-02 | M |
| Q-26 | Incremental search and navigate backward/forward | QE-002 | 1 | should | Q-02 | M |
| Q-27 | Split editor view | QE-001 | 1 | should | Q-02 | M |
| Q-28 | Printing of editor text and results | QE-001, RS-001 | 1 | could | Q-01 | M |
| Q-29 | IntelliSense metadata cache on a background connection | QE-004 | 1 | must | Q-13 | L |
| Q-30 | Completion list: keywords and object names by context | QE-004 | 1 | must | Q-29, Q-03, F-22 | L |
| Q-31 | Completion: columns via alias resolution, Complete Word | QE-004 | 1 | must | Q-30 | L |
| Q-32 | IntelliSense toggle, Refresh Local Cache, size limit | QE-004 | 1 | must | Q-30 | S |
| Q-33 | Quick Info tooltips | QE-004 | 1 | should | Q-29 | M |
| Q-34 | Parameter Info | QE-004 | 1 | should | Q-29 | M |
| Q-35 | Error squiggles and Error List window | QE-004 | 1 | should | Q-31 | L |
| Q-36 | Open Server in Object Explorer | QE-005 | 1 | should | Q-13, O-03 | S |
| Q-37 | Client Statistics tab | QE-006 | 1 | should | Q-17 | M |
| Q-38 | Reconnect on execute after connection loss | QE-003 | 1 | should | Q-11, Q-13 | S |
| Q-39 | Rename Tab for unsaved query tabs | QE-001 | 1 | should | Q-01, S-17 | S |
| Q-40 | Editor margin bar: zoom, issues, Ln/Ch, selection size, whitespace, line endings, encoding | QE-002 | 1 | must | Q-02, Q-04 | M |
| Q-41 | Edit ▸ Advanced line commands: move lines, toggle line/block comment, sort and join lines, expand selection, word wrap toggle | QE-002, SH-002 | 1 | should | Q-07 | M |
| Q-42 | Edit ▸ Advanced ▸ Set End of Line Sequence, Set Indentation, Set Encoding | QE-001, QE-002, SH-002 | 1 | should | Q-40 | S |
| Q-43 | Multiple carets (Edit ▸ Multiple Carets) | QE-002, SH-002 | 1 | could | Q-25 | M |
| Q-44 | <a id="q-44"></a>Render IME preedit inline at the caret once AvaloniaEdit supports it, then rerun the two-backend composition check | QE-002 | 1 | should | F-20 | S |

## Epic 5: Results

| # | Issue title | Spec ID(s) | Phase | Priority | Depends on | Size |
| --- | --- | --- | --- | --- | --- | --- |
| R-01 | Virtualized results grid: headers, row numbers, streaming | RS-001 | 1 | must | Q-17, Q-18 | L |
| R-02 | Cell rendering by data type (locale-aware money/float), NULL display | RS-001 | 1 | must | R-01 | M |
| R-03 | Highlight selected cells, rows, columns and ranges during mouse and keyboard selection | RS-001 | 1 | must | R-01 | M |
| R-04 | Column resize, auto-fit, data-type tooltip | RS-001 | 1 | must | R-01 | S |
| R-05 | Multiple result sets layout with splitters | QE-006, RS-001 | 1 | must | R-01 | M |
| R-06 | Copy and Copy with Headers | RS-002 | 1 | must | R-03 | M |
| R-07 | Save Results As CSV with headers option and encoding | RS-002 | 1 | must | R-01 | M |
| R-08 | Save as JSON, XML and Markdown | RS-002 | 1 | should | R-07 | M |
| R-15 | Save as Excel workbook | RS-002 | 1 | should | R-07 | M |
| R-09 | XML/JSON cell links opening in a viewer tab | RS-001 | 1 | should | R-02, S-12 | M |
| R-10 | Messages tab: formats, error coloring, line translation, navigation | RS-004 | 1 | must | Q-17, Q-09 | M |
| R-11 | Results to Text: column-aligned formatter | RS-003 | 1 | must | Q-17 | M |
| R-12 | Results to Text: delimited formats and options | RS-003 | 1 | should | R-11, Q-21 | S |
| R-13 | Results to File | RS-003 | 1 | should | R-11 | S |
| R-14 | Grid zoom and Grid Results font setting | RS-001 | 1 | should | R-01, D-19 | S |
| R-16 | Query status bar grid position (Row, Col) and encrypted-connection lock | QE-007 | 1 | should | Q-16, R-03 | S |

## Epic 6: Dialogs

| # | Issue title | Spec ID(s) | Phase | Priority | Depends on | Size |
| --- | --- | --- | --- | --- | --- | --- |
| D-01 | Task dialog frame: page list, connection and progress panels, OK/Cancel | DLG-002 | 1 | must | F-01, F-04 | L |
| D-02 | Script button with targets and change tracking hook | DLG-002 | 1 | must | D-01, Q-01 | M |
| D-03 | Standard error box with nested details and copy | DLG-002 | 1 | must | F-01 | S |
| D-04 | Wizard frame with step list and execution page | DLG-002 | 1 | must | F-01 | M |
| D-05 | Server folder/file picker | DLG-005 | 1 | should | D-01 | M |
| D-06 | Server Properties: General page | DLG-003 | 1 | must | D-01, S-24, O-14 | S |
| D-07 | Server Properties: Memory, Connections, Database Settings | DLG-003 | 1 | should | D-06, D-02 | L |
| D-08 | Server Properties: Security (incl. proxy account, Common Criteria) and Advanced (v22 rows) | DLG-003 | 1 | should | D-06, D-02 | M |
| D-42 | Server Properties: Processors (affinity grid, worker threads) | DLG-003 | 1 | could | D-06 | M |
| D-09 | Database Properties: General and Files | DLG-004 | 1 | must | D-01, S-24, O-14 | L |
| D-10 | Database Properties: Options page | DLG-004 | 1 | must | D-09, D-02 | L |
| D-11 | Database Properties: Filegroups and Extended Properties | DLG-004 | 1 | should | D-09 | M |
| D-12 | New Database: General page and create | DLG-005 | 1 | must | D-01, D-02 | L |
| D-13 | New Database: Options, Filegroups, autogrowth sub-dialog | DLG-005 | 1 | should | D-12, D-10 | M |
| D-14 | Table Properties: General and Storage | DLG-006 | 1 | must | D-01, S-24, O-15 | M |
| D-15 | Table Properties: Extended Properties, Change Tracking | DLG-006 | 1 | should | D-14 | S |
| D-16 | Login dialog: General page (create and edit SQL logins) | DLG-007 | 1 | must | D-01, D-02, O-16 | L |
| D-17 | Login dialog: Server Roles and Status | DLG-007 | 1 | must | D-16 | M |
| D-18 | Login dialog: User Mapping | DLG-007 | 1 | must | D-16 | L |
| D-19 | Options document tab: category tree, scrolling page, search, immediate apply, Edit settings as JSON | DLG-010 | 1 | must | F-03, S-12 | L |
| D-41 | Options: Fonts and Colors | DLG-010 | 1 | must | D-19, Q-03, F-24 | M |
| D-20 | Options: Environment (General, Startup, Visual Experience, Connection Dialog, Tabs, Windows) | DLG-010 | 1 | must | D-19 | M |
| D-21 | Options: Keyboard page with rebinding and Query Shortcuts | DLG-010, SH-007 | 1 | must | D-19, S-21 | L |
| D-22 | Delete Object dialog | DLG-011 | 1 | must | D-01, O-14 | M |
| D-23 | Options: Text Editor pages | DLG-010 | 1 | should | D-19, Q-08 | M |
| D-24 | Options: Query Execution and Query Results defaults | DLG-010, QE-008 | 1 | must | D-19, Q-20 | M |
| D-25 | Options: Object Explorer (Commands, Scripting), Designers, Output Window | DLG-010 | 1 | must | D-19, S-24 | M |
| D-26 | Table Designer: document tab, column grid, type list | DLG-008 | 1 | must | S-12, O-15 | L |
| D-27 | Table Designer: Column Properties pane | DLG-008 | 1 | must | D-26, S-24 | L |
| D-28 | Table Designer: primary key, save new table with name prompt | DLG-008 | 1 | must | D-26 | M |
| D-29 | Table Designer: change script for in-place alterations | DLG-008 | 1 | must | D-28 | L |
| D-30 | Table Designer: table re-creation path and safety options | DLG-008 | 1 | must | D-29 | L |
| D-31 | Table Designer: menu, toolbar, Generate Change Script | DLG-008 | 1 | should | D-29, S-02 | M |
| D-32 | Table Designer: Relationships dialog | DLG-008 | 1 | should | D-29 | L |
| D-33 | Table Designer: Indexes/Keys and Check Constraints dialogs | DLG-008 | 1 | should | D-29 | L |
| D-34 | Bind Introduction and Choose Objects pages to SMO object selection | DLG-009 | 1 | must | D-04, O-14 | S |
| D-35 | Map Set Scripting Options and Advanced choices to SMO options | DLG-009 | 1 | must | D-34, S-24 | M |
| D-36 | Run SMO generation in dependency order and verify replay | DLG-009 | 1 | must | D-35, O-28, O-29, O-31 | M |
| D-37 | Write SMO output to selected targets and per-object files, and report progress | DLG-009 | 1 | must | D-36 | M |
| D-38 | Map the data scripting option to SMO and verify replayed INSERT data | DLG-009 | 1 | should | D-36 | M |
| D-39 | Login dialog: Securables page | DLG-007 | 1 | should | D-16 | L |
| D-40 | Permissions pages for server, database and table | DLG-003, DLG-004, DLG-006 | 1 | could | D-39 | M |
| D-44 | Options: Environment ▸ Documents (external change detection and reload, line-ending check, save encoding) | DLG-010, QE-001 | 1 | should | D-19, Q-04 | M |
| D-45 | Options: Environment ▸ AutoRecover and backup of unsaved query files | DLG-010, QE-001 | 1 | could | D-44 | M |

## Epic 7: Phase 2

| # | Issue title | Spec ID(s) | Phase | Priority | Depends on | Size |
| --- | --- | --- | --- | --- | --- | --- |
| P-01 | Estimated and actual plan capture; Execution plan tab | P2-001 | 2 | should | Q-17 | M |
| P-02 | Plan layout and rendering (nodes, arrows, costs, zoom, pan) | P2-001 | 2 | should | P-01 | L |
| P-03 | Operator tooltips and Properties window integration | P2-001 | 2 | should | P-02, S-25 | M |
| P-04 | Operator icon set | P2-001 | 2 | should | P-02 | L |
| P-05 | Save, open and show XML of `.sqlplan` files | P2-001 | 2 | should | P-02 | S |
| P-06 | Plan comparison view | P2-001 | 2 | could | P-05 | L |
| P-07 | Live Query Statistics | P2-001 | 2 | could | P-02 | L |
| P-08 | Activity Monitor: tab, Overview graphs, refresh control | P2-002 | 2 | should | S-12, F-05 | L |
| P-09 | Activity Monitor: Processes pane with details and kill | P2-002 | 2 | should | P-08 | M |
| P-10 | Activity Monitor: waits, file I/O, expensive queries panes | P2-002 | 2 | should | P-08 | L |
| P-11 | Template Browser window and shipped templates | P2-003 | 2 | should | S-11, Q-01 | L |
| P-12 | Specify Values for Template Parameters dialog | P2-003 | 2 | should | Q-02 | S |
| P-13 | Registered Servers: window, groups, registration dialog | P2-004 | 2 | should | S-11, C-06 | L |
| P-14 | Registered Servers: export, import, Register from Object Explorer | P2-004 | 2 | should | P-13 | M |
| P-15 | Multi-server query on a server group | P2-004 | 2 | could | P-13, Q-10 | L |
| P-16 | Solution Explorer window and project/solution file formats | P2-005 | 2 | could | S-11 | L |
| P-17 | Project items: add, remove, rename, connection association | P2-005 | 2 | could | P-16 | L |
| P-18 | Quick Find and Quick Replace panel | P2-006 | 2 | should | Q-02 | L |
| P-19 | Regular expression and wildcard search modes | P2-006 | 2 | should | P-18 | S |
| P-20 | Find in Files, Replace in Files, Find Results windows | P2-006 | 2 | could | P-18, S-11 | L |
| P-21 | Snippet engine: file format, picker, placeholders | P2-007 | 2 | could | Q-02 | L |
| P-22 | Surround With and Code Snippets Manager | P2-007 | 2 | could | P-21 | M |
| P-23 | SQLCMD mode: toggle, coloring, `:setvar`, variable substitution | P2-008 | 2 | should | Q-09, Q-03 | M |
| P-24 | SQLCMD mode: `:r`, `:connect`, `:on error`, `:out`, `:error`, `:exit`, `!!` | P2-008 | 2 | should | P-23 | L |
| P-25 | Import Flat File: format and type detection | P2-009 | 2 | should | — | L |
| P-26 | Import Flat File: wizard pages and bulk load | P2-009 | 2 | should | P-25, D-04 | L |
| P-27 | Import/Export wizard: frame, Welcome, Choose a Data Source / Destination (flat file, engine) | P2-010 | 2 | should | D-04, C-03 | L |
| P-50 | Wizard: Specify Table Copy or Query, Provide a Source Query, Select Source Tables and Views | P2-010 | 2 | should | P-27 | M |
| P-51 | Wizard: flat-file source tabs (General, Columns, Advanced, Preview) and Configure Flat File Destination | P2-010 | 2 | should | P-27 | L |
| P-52 | Wizard: Column Mappings and Create Table SQL Statement | P2-010 | 2 | should | P-50 | M |
| P-53 | Wizard: Review Data Type Mapping, run engine, Complete and Performing Operation | P2-010 | 2 | should | P-51, P-52 | L |
| P-28 | Back Up Database: General page and execution with progress | P2-011 | 2 | should | D-01, D-05 | L |
| P-29 | Back Up Database: Media Options and Backup Options | P2-011 | 2 | should | P-28 | M |
| P-30 | Restore Database: device source, plan grid, execution | P2-012 | 2 | should | D-01, D-05 | L |
| P-31 | Restore Database: Files and Options pages | P2-012 | 2 | should | P-30 | M |
| P-32 | Restore Database: history-based plans and timeline | P2-012 | 2 | could | P-30 | L |
| P-33 | Agent node, Jobs folder, job context menu, start/stop | P2-013 | 2 | should | O-02 | M |
| P-34 | Job Properties: General and Steps with step dialog | P2-013 | 2 | should | P-33, D-01 | L |
| P-35 | Job Properties: Schedules with schedule dialog | P2-013 | 2 | should | P-34 | L |
| P-36 | Job history viewer | P2-013 | 2 | should | P-33 | L |
| P-37 | Job Activity Monitor | P2-013 | 2 | should | P-33 | M |
| P-54 | Job Properties: Alerts and Notifications pages | P2-013 | 2 | should | P-34 | M |
| P-55 | Alerts node and Alert Properties (General, Response, Options) | P2-013 | 2 | could | P-33 | L |
| P-56 | Operators node and Operator Properties | P2-013 | 2 | could | P-33 | M |
| P-57 | Proxies node and Proxy Account Properties | P2-013 | 2 | could | P-33 | M |
| P-58 | SQL Server Agent Properties pages and Agent error logs | P2-013 | 2 | could | P-33, P-36 | L |
| P-38 | XEvent Profiler nodes, session creation, start/stop | P2-014 | 2 | should | O-11 | M |
| P-39 | Live event viewer grid with details pane | P2-014 | 2 | should | P-38, S-12 | L |
| P-40 | Event viewer filters, column chooser, grouping, export | P2-014 | 2 | could | P-39 | L |
| P-41 | Query Store folder and Top Resource Consuming Queries report | P2-015 | 2 | could | P-02, O-03 | L |
| P-42 | Regressed Queries, force/unforce plan | P2-015 | 2 | could | P-41 | M |
| P-43 | Remaining Query Store reports and properties page | P2-015 | 2 | could | P-41, D-09 | L |
| P-44 | Report viewer and declarative report format | P2-016 | 2 | could | S-12 | L |
| P-45 | Database standard reports | P2-016 | 2 | could | P-44 | L |
| P-46 | Server standard reports | P2-016 | 2 | could | P-44 | L |
| P-59 | Modern connection dialog: layout toggle, History/Browse lists, favorites, filter | P2-017 | 2 | should | C-04, C-06 | L |
| P-60 | Modern connection dialog: form, Advanced grid, Connection String tab, custom name and color, Reset | P2-017 | 2 | should | P-59 | M |
| P-61 | Connection dialog setting and import/export of connection history | P2-017, DLG-010 | 2 | should | P-59, D-20 | S |
| P-62 | Entra Password, Service Principal, Managed Identity and Default authentication | DLG-001 | 2 | should | C-13 | M |
| P-63 | SQL formatter engine: parse and format selection or document | P2-018 | 2 | should | Q-02, F-22 | L |
| P-64 | SQL formatter settings, `.editorconfig` overrides, format on save | P2-018, DLG-010 | 2 | should | P-63, D-19 | M |
| P-65 | Query Options: Results ▸ Multiserver page | QE-008, P2-004 | 2 | could | Q-21 | S |

## Suggested order

1. Epic 0, then S-01, S-02, S-07, S-11, S-12, C-01 to C-04: an empty app that can connect.
2. O-01 to O-05, Q-01 to Q-03, Q-09, Q-10, Q-17, Q-18, R-01, R-02, R-10: browse and run a query.
3. Remaining `must` rows of Epics 1 to 6.
4. `should` rows of Phase 1, then Phase 2 by priority.
