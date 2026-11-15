# SH-001 Main window shell

## 1. ID & name
`SH-001` Main window shell

## 2. Purpose
The single top-level window that hosts every other part of TSDM: menu bar, toolbars, docked tool
windows, the central document well and the status bar. It also defines startup behavior and the
empty state.

## 3. Phase / Priority
Phase 1. Priority: must.

## 4. Layout
Default size 1280×800, minimum 800×500, remembered between sessions (size, position, maximized
state). `UNSPECIFIED (OQ-004)`: the source gives no pixel sizes; these are best guesses.

```
+--------------------------------------------------------------------------------------+
| [app icon] SQLQuery1.sql - srv01.Sales (sa (57)) - TSDM                    [_][□][X] |  title bar
+--------------------------------------------------------------------------------------+
| File  Edit  View  Query  Project  Tools  Window  Help                                |  menu bar (SH-002)
+--------------------------------------------------------------------------------------+
| ⋮ ◀▾ ▶ | 📄▾ 📂 💾 🗐 | [New Query] | ✂ ⧉ 📋 | ↶▾ ↷▾ | [find box      ▾] | 🔧 ...      |  Standard toolbar (SH-003)
| ⋮ 🔌 🔁 | [master        ▾] | ▶ Execute ■ ✓ | plan opts isense | ... | ⇤ ⇥ |          |  SQL Editor toolbar (SH-004)
+----------------------+---------------------------------------------------------------+
| Object Explorer  ▾📌X| SQLQuery1.sql - sr...(57))* 📌 X | SQLQuery2.sql ...     ▾    |  document tab strip
| Connect▾ 🔌 ✖ ■ ▽ ⟳ | +-----------------------------------------------------------+ |
| ⊟ srv01 (SQL Server | | SELECT * FROM dbo.Customers                               | |
|   ⊟ Databases       | |                                                           | |  query editor (QE-001)
|     ⊞ System Datab..| +-----------------------------------------------------------+ |
|     ⊞ Sales         | | Results | Messages |                                      | |
|   ⊞ Security        | | grid ...                                                  | |
|   ⊞ Server Objects  | +-----------------------------------------------------------+ |
|   ⊞ Management      | | ✔ Query executed successfully. | srv01 (16.0) | sa (57)..| |  editor status bar (QE-007)
+----------------------+---------------------------------------------------------------+
| Ready                                                    Ln 1    Col 1    Ch 1   INS |  application status bar (SH-005)
+--------------------------------------------------------------------------------------+
```

Regions, top to bottom:

1. **Title bar.** Text is `<active document title> - TSDM`; with no document open it is `TSDM`.
   When a solution is open: `<solution name> - TSDM`. The format required by the project brief
   (`TSDM - <server> - <file>`) is satisfied by the document title itself containing server and
   file; see QE-001 for the document title format. Running as root adds ` (Administrator)`
   after the product name, matching the screenshots of the reference app run elevated.
2. **Menu bar** (SH-002). Cannot be hidden.
3. **Toolbar area.** Rows of dockable toolbars. Default: Standard on row 1; SQL Editor on row 2,
   shown automatically while a query editor is the active document.
4. **Work area.** Document well in the center; tool windows docked on the four sides (SH-006).
   Default layout: Object Explorer docked left at 300 px wide; nothing else visible.
5. **Application status bar** (SH-005), 22 px high.

### Empty state
With no documents open the document well shows a plain background in the theme's well color (dark
slate in the default theme, as in the reference screenshots) and no start page.
`UNSPECIFIED (OQ-041)`: the reference app shows no start page; TSDM follows that.

## 5. Controls

| Control | Type | Label text | Default | Enabled when | Behavior |
| --- | --- | --- | --- | --- | --- |
| Title bar | window decoration | see Layout | `TSDM` | always | Uses the desktop's native decoration. |
| Menu bar | menu bar | SH-002 | visible | always | Alt focuses it. |
| Toolbar area | toolbar container | — | Standard visible | always | Right-click lists toolbars with check marks (SH-002 View ▸ Toolbars). |
| Document well | tabbed container | — | empty | always | Hosts document windows (SH-006). |
| Tool window frames | dock panels | per window | OE left | always | SH-006. |
| Status bar | status bar | SH-005 | `Ready` | always | SH-005. |

## 6. Menus & context menus
- Menu bar: SH-002.
- Right-click on empty toolbar area: list of toolbars (check = visible) in alphabetical order:
  `SQL Editor`, `Standard`, `Table Designer`, `Text Editor`†; no Customize entry (out of scope).
- Right-click on the title bar: the desktop environment's own window menu.

## 7. Behavior

### Startup
1. Read settings (DLG-010, Environment ▸ Startup). Option **At startup** has five values:

   | Value | Result |
   | --- | --- |
   | Open Object Explorer (default) | Shows the Connect to Server dialog (DLG-001); on success OE shows the server. |
   | Open new query window | Connect dialog, then one query editor on that connection. |
   | Open Object Explorer and query window | Connect dialog, then both. |
   | Open Object Explorer and Activity Monitor | Connect dialog, then OE and Activity Monitor (falls back to OE only until P2-002 exists). |
   | Open empty environment | No dialog, no connection, empty document well. |

2. Restore the saved window layout (SH-006). If the layout file is missing or corrupt, use the
   default layout and continue without an error dialog.
3. If the Connect dialog is canceled at startup, the main window stays open in the empty state.
4. Files passed on the command line are opened as query editors after startup; each asks for a
   connection unless connection arguments were given (see Command line).

### Command line
`UNSPECIFIED (OQ-042)` best guess, adapted from the reference app's documented utility options:

| Argument | Meaning |
| --- | --- |
| `file ...` | Files to open (`.sql`, `.sqlplan`). |
| `-S server` | Server to connect to. |
| `-d database` | Initial database. |
| `-U login` | SQL login name (password is always prompted or read from the keyring). |
| `-A auth` | Authentication method name. Version 22 replaced the older `-E`/`-G` switches with `-A`. |
| `-nosplash` | Skip the splash screen. |
| `--help` | Print usage and exit. |

### Closing
1. For every modified document, apply the save prompt rules in QE-001 (one combined
   "Save changes to the following items?" list with Yes / No / Cancel).
2. For every query editor with an open transaction, apply the open-transaction check (QE-003).
3. Cancel at any prompt aborts the close.
4. Save window layout and MRU lists, close all connections, exit.

### Long-running operations
The shell never blocks. Any operation over 200 ms shows the busy text in the application status
bar (SH-005). All server calls run off the UI thread.

### Themes
Version 22 of the reference app removed its blue theme and ships Light, Dark and additional
tinted themes. TSDM ships **Light** and **Dark** and follows the desktop color scheme by default.
`UNSPECIFIED (OQ-025)`.

## 8. Keyboard shortcuts
| Action | Shortcut |
| --- | --- |
| Focus menu bar | Alt |
| Toggle full screen | Shift+Alt+Enter |
| Exit | Alt+F4 |
| Window system menu | Alt+Space (desktop-provided) |

Full table: SH-007.

## 9. SQL it runs
None.

## 10. Linux adaptation
- Window decorations, snapping and the system menu come from the desktop environment (X11 or
  Wayland); TSDM does not draw its own title bar.
- " (Administrator)" is shown when the effective uid is 0.
- Settings and layout live in `$XDG_CONFIG_HOME/tsdm/` (default `~/.config/tsdm/`); caches in
  `$XDG_CACHE_HOME/tsdm/`.
- A `.desktop` file registers TSDM for `.sql` and `.sqlplan` MIME types instead of the reference
  app's file-association options page.

## 11. Acceptance criteria
- [ ] First launch shows the main window at 1280×800 with the menu bar, Standard toolbar, Object Explorer docked left and the application status bar reading `Ready`.
- [ ] With the default startup option, the Connect to Server dialog opens on top of the main window at launch.
- [ ] Canceling the startup Connect dialog leaves an empty main window with title `TSDM`.
- [ ] With "Open empty environment" selected, no dialog appears at launch.
- [ ] Activating a query editor sets the title bar to `<document title> - TSDM`; closing all documents resets it to `TSDM`.
- [ ] The SQL Editor toolbar appears when a query editor becomes active and its buttons are disabled when no query editor is active.
- [ ] Window size, position and maximized state persist across restarts.
- [ ] Closing with unsaved editors shows one combined save prompt; Cancel keeps the app open.
- [ ] `tsdm a.sql b.sql` opens two editor tabs named after the files.
- [ ] No UI text contains the reference app's product or vendor name.

## 12. Dependencies
SH-002, SH-003, SH-004, SH-005, SH-006, DLG-001, DLG-010, QE-001.

## 13. Sources
- https://learn.microsoft.com/ssms/sql-server-management-studio-ssms
- https://learn.microsoft.com/ssms/tutorials/ssms-configuration
- https://learn.microsoft.com/ssms/menu-help/options-environment-startup-page
- https://learn.microsoft.com/ssms/understand-sql-server-management-studio-windows-management
- https://learn.microsoft.com/ssms/ssms-utility
- https://learn.microsoft.com/ssms/release-notes-22
- Screenshots described: `media/sql-server-management-studio-ssms/ssms.png`, `tutorials/media/ssms-configuration/toolbar.png`.
