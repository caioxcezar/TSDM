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

Layout below follows version 22 screenshots (`research/screenshots/ssms.png`,
`screenshot_20261116_004745.png`, `color-theme-options.png`).

```
+--------------------------------------------------------------------------------------+
| [app icon] SQLQuery1.sql - srv01.Sales* - TSDM                              [_][□][X] |  title bar
+--------------------------------------------------------------------------------------+
| File Edit View Query Project Tools Window Help   [🔍 Search ▾]               Sign in  |  menu bar (SH-002) + feature search
+--------------------------------------------------------------------------------------+
| ⋮ ◀▾ ▶ | 📄▾ 💾 🗐 | [New Query] 🗎 | ↶▾ ↷▾ | 📊 🗁 … |                                   |  Standard toolbar (SH-003)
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
|   ⊞ Management      | | 100 % ▾ ✔ No issues found        Ln: 1 Ch: 1  TABS  LF UTF-8| |  editor margin bar (QE-002)
|                      | | ✔ Query executed successfully. 🔒 srv01 (16.0) sa (57) ..| |  query status bar (QE-007)
+----------------------+---------------------------------------------------------------+
| Ready                                                                           🔔  |  application status bar (SH-005)
+--------------------------------------------------------------------------------------+
```

Regions, top to bottom:

1. **Title bar.** Version 22 shows `<file name> - <connection>.<database>[*] - <product>`
   (screenshot: `SQLQuery2.sql - SQL Server 2025.WideWorldImporters* - …`), where
   `<connection>` is the connection's custom name if one was given, else the server name, and `*`
   marks unsaved changes. TSDM: `<file name> - <server>.<database>[*] - TSDM`, e.g.
   `SQLQuery1.sql - srv01.Sales* - TSDM`; for a non-query document `<document title> - TSDM`;
   with no document `TSDM`; with a solution open and no document `<solution name> - TSDM`.
   This satisfies the brief's `TSDM - <server> - <file>` intent (server and file are both
   present). Running as root adds ` (Administrator)` after the product name, as the reference
   does when elevated.
2. **Feature search** (`could`). A `Search ▾` box in the title/menu bar row (version 22
   screenshots; the presenter-mode page calls it the "Feature Search" window) finds menu
   commands and settings by name and runs the chosen one.
3. **Menu bar** (SH-002). Cannot be hidden.
4. **Toolbar area.** Rows of dockable toolbars. Default: Standard on row 1; SQL Editor on row 2,
   shown automatically while a query editor is the active document.
5. **Work area.** Document well in the center; tool windows docked on the four sides (SH-006).
   Default layout: Object Explorer docked left at 300 px wide; nothing else visible.
6. **Application status bar** (SH-005), 22 px high.

### Empty state
With no documents open the document well shows a plain background in the theme's well color (dark
slate in the default theme, as in the reference screenshots) and no start page. Version 22 offers
a "Start window" startup choice (settings screenshot); it is a launcher dialog and is out of
scope for TSDM (see out-of-scope.md).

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
  `SQL Editor`, `Standard`, `Table Designer`, `Text Editor`; no Customize entry (out of scope). The reference list (M-VIEW-TOOLBARS-NC) has 15 toolbars with SQL Editor and Standard checked by default; TSDM lists only its four.
- Right-click on the title bar: the desktop environment's own window menu.

## 7. Behavior

### Startup
1. Read settings (DLG-010, Environment ▸ General ▸ **On startup, open** in version 22; the
   version 21 page calls it **At startup**). TSDM offers the five documented values below.
   Version 22 screenshots also show `Start window` and `Empty environment` as labels; TSDM
   uses `Empty environment` as the label of the last row and omits `Start window`.

   | Value | Result |
   | --- | --- |
   | Open Object Explorer (default) | Shows the Connect to Server dialog (DLG-001); on success OE shows the server. |
   | Open new query window | Connect dialog, then one query editor on that connection. |
   | Open Object Explorer and query window | Connect dialog, then both. |
   | Open Object Explorer and Activity Monitor | Connect dialog, then OE and Activity Monitor (falls back to OE only until P2-002 exists). |
   | Empty environment (v21 label: Open empty environment) | No dialog, no connection, empty document well. |

2. Restore the saved window layout (SH-006). If the layout file is missing or corrupt, use the
   default layout and continue without an error dialog.
3. If the Connect dialog is canceled at startup, the main window stays open in the empty state.
4. When file paths are supplied, restore the window layout and open those files in order in place
   of the configured startup action. Each SQL file asks for its own connection unless connection
   arguments were given (see Command line). Canceling a file's connection dialog leaves its editor
   disconnected and continues opening the remaining files.

### Command line
Documented by the reference's command-line utility page; version 22 replaced `-E` and `-G` with
`-A` (release notes). TSDM accepts:

| Argument | Meaning |
| --- | --- |
| `scriptfile ...` | Files to open, separated by spaces or commas (an existing file's name is never split). SQL scripts open in the query editor. Plan files open as text pending graphical plan support (P-05). |
| `projectfile`, `solutionfile` | Project or solution to open (P2-005). |
| `-S servername` | Server to connect to. |
| `-d databasename` | Initial database. |
| `-U username` | Login for SQL Server Authentication. There is no password switch (the reference removed `-P`); the password comes from the keyring or a prompt. |
| `-A authentication` | Authentication method: `SqlPassword`, `Kerberos`, `EntraInteractive`. Without `-A`, `-U` implies `SqlPassword` and no `-U` implies `Kerberos`. |
| `-nosplash` | Skip the splash screen. |
| `-log [filename]` | Write an activity log for troubleshooting; must be the last switch. Default file `$XDG_STATE_HOME/tsdm/activity.log`. |
| `-?`, `--help` | Print usage and exit. |

Files with query extensions are connected automatically when connection switches are given;
otherwise each asks for a connection (documented behavior). TSDM never runs queries from the
command line (the reference points users to the command-line query tool for that).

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
Version 22 has a **Tools ▸ Theme ▸** submenu (capture M-TOOLS-THEME-NC) with 14 rows: `Light`,
`Dark`, eleven tinted themes in alphabetical order, and `Use system setting` (no separator above
it). Each named row has a small color swatch; the current theme's swatch has a selection frame.
**Tools ▸ Editor Appearance ▸** (M-TOOLS-EDITORAPP-NC) gives the editor a different theme from the
shell. Each tinted theme sits on a light or a dark base: its swatch inset shows a light or dark
editor, and `Match Theme` gives the editor that base.

TSDM offers the same number of entries (13 named themes plus `Use system setting`), with its own
names and palettes. TSDM never copies the reference's names, colors or theme files; the table
records which reference row each TSDM theme stands in for, so the menu keeps the same shape and
the same light/dark split. Accent and background values are TSDM's own picks, chosen to stay
clear of the reference values.

| # | TSDM label | Base | TSDM accent | TSDM shell background | Stands in for (reference) |
| --- | --- | --- | --- | --- | --- |
| 1 | Light | light | `#3B5BDB` | `#F3F3F5` | Light |
| 2 | Dark | dark | `#8EA2FF` | `#1F1F23` | Dark |
| 3 | Amethyst | dark | `#C4A8F0` | `#3A2559` | Juicy Plum |
| 4 | Apricot | light | `#9A4A12` | `#F7D9B8` | Mango Paradise |
| 5 | Citrine | light | `#6E5A0E` | `#F2E7B6` | Sunny Day |
| 6 | Ember | dark | `#FF9E8A` | `#5A1A14` | Spicy Red |
| 7 | Evergreen | dark | `#9AD8A8` | `#1C3A26` | Mystical Forest |
| 8 | Glacier | light | `#22646E` | `#D3E9EC` | Icy Mint |
| 9 | Graphite | dark | `#B9C3D1` | `#2E3540` | Cool Slate |
| 10 | Harbor | light | `#24506B` | `#C9DCEA` | Cool Breeze |
| 11 | Linen | light | `#7D4E42` | `#F3E8E3` | Silky Pink |
| 12 | Midnight | dark | `#9CC0EE` | `#13263F` | Moonlight Glow |
| 13 | Petal | light | `#9C1F52` | `#F8C6DA` | Bubblegum |
| 14 | Use system setting | — | — | — | Use system setting |

Menu shape: `Light`, `Dark`, then the eleven tinted themes alphabetically by TSDM label, then
`Use system setting` with no separator, matching the reference. Each named row shows a swatch
drawn from that theme's own resources (shell background with an editor-base inset); the current
theme's swatch has a selection frame. `Use system setting` has no swatch; when it is the current
choice, a bullet (●) shows in the swatch column and no named theme's swatch is framed (observed on
the reference 2026-11-19).

Default `Use system setting`. With it, TSDM follows the desktop's light or dark preference and
applies the **System light theme** (default `Light`) or **System dark theme** (default `Dark`)
setting (DLG-010). The reference lists all 13 named themes in both settings (observed
2026-11-19), and TSDM does the same.

Each palette is a JSON resource loaded at startup from `Themes/Palettes` beside the application
(F-24). To add a palette, copy a shipped file to a new name, change its `Name` and color values,
and keep its `Base` set to `Light` or `Dark`. It appears in the menu on the next launch, and
all selections apply to open windows immediately. With `Use system setting`, a change of the
desktop's light/dark preference while TSDM runs switches to the matching System theme at once.

Editor Appearance's `Light` and `Dark` give the editor the shipped `Light` and `Dark` palettes.
`Light Extra Contrast` and `Dark Extra Contrast` use editor-only palettes (`LightExtraContrast`,
`DarkExtraContrast`) in `Themes/EditorPalettes` beside the application. They use the same JSON
format on a `Light` or `Dark` base. They never appear under Tools ▸ Theme. The shared UI typeface is Selawik at 9 pt.
The font licenses ship alongside the font resources. Phase 1 must: `Light`, `Dark`, `Use system setting` (S-28).
The eleven tinted themes are `should` (S-36).

### Presenter mode (could)
View ▸ Presenter Mode ▸ `Toggle Presenter Mode` (Ctrl+Shift+F5, not customizable), `Edit
Presenter Mode Settings` (opens a small settings file with environment and editor font family and
size), `Restore Default Font Settings`. Toggling switches all fonts to the presenter values and
back (documented).

## 8. Keyboard shortcuts
| Action | Shortcut |
| --- | --- |
| Focus menu bar | Alt |
| Toggle full screen | Shift+Alt+Enter |
| Toggle presenter mode | Ctrl+Shift+F5 |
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
- A `.desktop` file (`org.tsdm.TSDM.desktop`, `Exec=Tsdm.App %F`) registers TSDM for `.sql` and
  `.sqlplan` MIME types instead of the reference app's file-association options page. `.sql` uses
  the shared `application/sql` type (alias `text/x-sql`). TSDM's shared-mime-info package
  `org.tsdm.TSDM.xml` defines `application/x-sqlplan` for `*.sqlplan`, a subclass of
  `application/xml`. The AppImage carries both files under `usr/share/` for AppImage integrators.
  `packaging/linux/install-desktop-integration.sh` installs them into `$XDG_DATA_HOME` for the
  current user. TSDM registers as a handler and leaves the default application to the user.
- A launcher passes each selected file as its own argument, so a startup argument that names an
  existing file opens that file even if its name contains commas.
- Windows test builds (not a supported platform) start without a console window. When started
  from a terminal, TSDM attaches to that terminal's console, so `--help`, startup errors and
  standard error messages print there. The terminal does not wait for TSDM to exit. (F-28)

## 11. Acceptance criteria
- [ ] First launch shows the main window at 1280×800 with the menu bar, Standard toolbar, Object Explorer docked left and the application status bar reading `Ready`.
- [ ] With the default startup option, the Connect to Server dialog opens on top of the main window at launch.
- [ ] Canceling the startup Connect dialog leaves an empty main window with title `TSDM`.
- [ ] With "Open empty environment" selected, no dialog appears at launch.
- [ ] Activating a query editor sets the title bar to `<file> - <server>.<database> - TSDM`, with `*` after the database while the editor has unsaved changes; closing all documents resets it to `TSDM`.
- [ ] `tsdm -S srv01 -U sa -d Sales q.sql` opens `q.sql` connected to srv01/Sales after a password prompt (or keyring).
- [ ] Tools ▸ Theme ▸ Dark switches the shell and editor to the dark theme without restart.
- [ ] Tools ▸ Theme lists 14 rows in the order of the §7 Themes table, with no separator and a framed swatch on the current theme, or a bullet (●) on `Use system setting` when it is current.
- [ ] Dropping a new theme resource file into the themes folder adds it to Tools ▸ Theme without a code change.
- [ ] The SQL Editor toolbar appears when a query editor becomes active and its buttons are disabled when no query editor is active.
- [ ] Window size, position and maximized state persist across restarts.
- [ ] Closing with unsaved editors shows one combined save prompt; Cancel keeps the app open.
- [ ] `tsdm a.sql b.sql` opens two editor tabs named after the files.
- [ ] No UI text contains the reference app's product or vendor name.

## 12. Dependencies
SH-002, SH-003, SH-004, SH-005, SH-006, DLG-001, DLG-010, QE-001.

## 13. Sources
- Reference capture (version 22.12): `docs/reference-captures/menus.md` M-VIEW-TOOLBARS-NC, M-TOOLS-THEME-NC, M-TOOLS-EDITORAPP-NC; Options ▸ Environment ▸ General ▸ Visual Experience drop-downs observed live on 2026-11-19.
- https://learn.microsoft.com/ssms/sql-server-management-studio-ssms
- https://learn.microsoft.com/ssms/tutorials/ssms-configuration
- https://learn.microsoft.com/ssms/menu-help/options-environment-startup-page
- https://learn.microsoft.com/ssms/understand-sql-server-management-studio-windows-management
- https://learn.microsoft.com/ssms/ssms-utility
- https://learn.microsoft.com/ssms/release-notes-22
- https://learn.microsoft.com/ssms/presenter-mode
- https://learn.microsoft.com/ssms/the-sql-server-management-studio-environment
- Screenshots in `research/screenshots/`: `ssms.png`, `screenshot_20261116_004745.png`, `color-theme-options.png`, `image_0005.png`, `unified-settings.gif`.
- Screenshots described: `media/sql-server-management-studio-ssms/ssms.png`, `tutorials/media/ssms-configuration/toolbar.png`.
