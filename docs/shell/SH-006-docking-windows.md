# SH-006 Docking and tabbed windows

## 1. ID & name
`SH-006` Docking and tabbed window system

## 2. Purpose
Lets the user arrange tool windows (dock, float, auto-hide, tab together) and document windows
(tabs, tab groups, floating documents), and persists the arrangement.

## 3. Phase / Priority
Phase 1. Priority: must for docking left/right/bottom, tabs, auto-hide, close, persist, reset.
Should for floating windows and tab groups. Could for pinned tabs and dock-as-document.

## 4. Layout

### Tool window frame
```
+--------------------------------------+
| Object Explorer              ▾  📌  X |   caption: title, window menu, auto-hide pin, close
+--------------------------------------+
| (window content)                     |
+--------------------------------------+
| Object Explorer | Properties |           tab strip at the bottom when several windows share a dock
```
The caption of the focused tool window is highlighted (yellow in the reference screenshots'
classic theme; accent color in TSDM themes).

### Document well
```
| SQLQuery1.sql - srv...(57))* 📌 X | SQLQuery2.sql - srv...(58)) | Object Explorer Details |  … ⚙ |
```
- Tabs on top (`Tab layout: Top`), left-aligned, newest tab inserted to the **left**: the
  option `Insert new tabs to the right of existing tabs` is off by default (O: Environment ▸
  Tabs ▸ Document Tabs, DLG-010).
- Tab width between 60 px (`Minimum tab width`) and 215 px (`Maximum tab width`); the selected
  tab's text is bold (`Bold text on selected tabs`, default on).
- Active tab shows a pin toggle and a close button; inactive tabs show them on hover.
- At the far right of the tab strip, `…` lists all documents in the well and `⚙` opens tab
  layout settings (version 22 screenshots).
- A modified document shows `*` after its title.

### Auto-hidden windows
Collapsed windows appear as labeled tabs on a thin strip along the window edge they were docked to.

### Dock targets
While dragging a window, a five-way guide diamond appears over the hovered pane (left, right,
top, bottom, center = tab with) and four edge guides appear at the main window borders. A
translucent preview shows where the window would land.

## 5. Controls

| Control | Type | Label | Default | Enabled when | Behavior |
| --- | --- | --- | --- | --- | --- |
| Caption bar | drag handle | window title | — | always | Drag to move/re-dock; double-click toggles float ↔ last dock. |
| Window Position | menu button `▾` | tooltip `Window Position` | — | always | Opens the window menu (section 6). |
| Auto Hide | toggle (pushpin) | tooltip `Auto Hide` | pinned (vertical pin) | docked | Collapses to the edge strip; horizontal pin icon while auto-hidden. |
| Close | button `X` | tooltip `Close` | — | always | Hides the tool window (reopen from View). |
| Document tab | tab | document title, tooltip = full path or full title | — | — | Click activates; middle-click closes; drag reorders or tears off. |
| Tab pin | toggle | tooltip `Toggle pin status` | unpinned | — | Pinned tabs move to the left of unpinned ones and stay when "Close All But Pinned" runs. |
| Tab close | button | tooltip `Close (Ctrl+F4)` | — | — | Closes with save prompt. |
| Active files | drop-down | — | — | ≥1 document | Lists documents alphabetically; click activates. |
| Splitters | drag bar, 4 px | — | — | — | Resize adjacent panes; min pane size 50 px. |

## 6. Menus & context menus

### Tool window menu (caption `▾`) — C-OE-TITLEMENU
| # | Item | Shortcut | Notes |
| --- | --- | --- | --- |
| 1 | Doc&k | | disabled while docked |
| 2 | Dock in &Tab Group | | docks the window as a tab of the document well |
| 3 | &Auto Hide | | |
| 4 | Move To &New Window | | floats the window |
| --- | | | |
| 5 | &Close | Shift+Esc | hides the tool window |

The item matching the current state is disabled. Access keys are underlined in this menu.

### Document tab context menu — C-TAB (one unsaved query tab open)
| # | Item | Shortcut | Notes |
| --- | --- | --- | --- |
| 1 | Save `<file name>` | Ctrl+S | |
| 2 | Rename Tab | | Only for unsaved query tabs (QE-001 §7). |
| 3 | Close | Ctrl+W | Ctrl+F4 also closes (SH-007). |
| 4 | Close Other Tabs | | disabled with one tab |
| 5 | Close Tabs to the Right | | disabled when the tab is the last one |
| 6 | Close All Tabs | | |
| 7 | Restore Closed Tab | Ctrl+K, Ctrl+Z | enabled when a closed document tab can be reopened |
| --- | | | |
| 8 | Move To New Window | | floats the document |
| 9 | Duplicate ▸ | | `could`: opens a second view of the document |
| --- | | | |
| 10 | Pin Tab | | toggles to Unpin Tab |
| --- | | | |
| 11 | Copy Full Path | | disabled for unsaved documents in TSDM (the reference leaves it enabled) |
| 12 | Open in File Explorer | | TSDM label `Open Containing Folder`; opens the folder in the desktop file manager; disabled for unsaved documents |

Tab groups (New Horizontal/Vertical Tab Group, Move to Next/Previous Tab Group) do not appear in
the version 22 Window menu or in the tab menu with a single tab; TSDM offers them in the tab
menu when the well has at least two tabs (`could`), as in earlier versions.

## 7. Behavior

### Tool windows
1. States: **docked**, **floating**, **auto-hidden**, **tabbed document**, **hidden**.
2. Dragging a caption undocks the window and shows dock targets; releasing over a target docks
   it there; releasing elsewhere floats it at that position. Esc during a drag cancels.
3. Several tool windows docked to the same target share the pane with tabs at the bottom.
4. Auto-hidden window: hovering or clicking its edge tab slides it over the work area (it does
   not resize the document well); it slides back when focus leaves and the pointer is outside.
5. Options (DLG-010, Environment ▸ General): "Close button affects active tool window only"
   (default on) and "Auto Hide button affects active tool window only" (default off). With the
   first off, Close hides every window in the tabbed pane; with the second on, only the active
   tab of the pane auto-hides.
6. Window ▸ Auto Hide All collapses every docked tool window.
7. Floating windows can be moved to other monitors and can host docked groups of their own.
   The tool menu's Float command opens a separate window. Its Dock command returns the tool to
   the main shell and restores keyboard focus to the active document when one is open.

### Documents
1. New documents open in the tab group that has focus.
2. New Horizontal Tab Group moves the active tab into a new group **below**; Vertical creates it
   to the **right**. When a group's last tab leaves, the group disappears.
3. Dragging a tab outside the well floats the document in its own window; dragging onto a dock
   target of the well creates a tab group there. **Dock** in a floating document's tab menu
   returns the same document to its previous tab group if that group still exists, or to the
   primary tab group.
4. Ctrl+Tab shows a navigator overlay with two columns (Active Tool Windows, Active Files);
   holding Ctrl and pressing Tab cycles; releasing Ctrl activates. Rebound shortcuts also
   move the highlight. When the triggering keystroke includes Ctrl, releasing Ctrl activates
   the selection. If the shortcut shares the first keystroke of a chord, the navigator opens
   in the originating window after the single-key fallback delay (SH-007 §7). Press Enter to
   activate the selection when the shortcut omits Ctrl or Ctrl was released before the
   navigator opened. Escape cancels the selection.
5. Closing a tab follows the save prompt in QE-001.
6. The tab title is elided in the middle with `...` so that the tab fits the maximum tab width
   (215 px by default); the tooltip always shows the full title. Observed: `SQLQuery1.s...MUser (56))`,
   `DESKTOP-9O...o.Customer` (SHELL-QE-OPEN, T-DESIGNER). While a query runs the right part
   is replaced by `Executing...` (`SQLQuery1.s...Executing...*`, G-Q3-EXECUTING).
7. Restore Closed Tab reopens documents in reverse order of closing within the current TSDM
   window. Saved files are read from storage. Untitled editors reopen with their previous
   names and any original generated script. Discarded edits stay discarded. A restored query
   opens disconnected with an empty results pane. Error log tabs and Table Designer tabs reopen
   through the current Object Explorer connection to their server. If a tab cannot be reopened,
   its entry stays in the close history so the user can retry.

### Full screen
1. View ▸ Full Screen and Shift+Alt+Enter toggle full screen for the window that hosts the
   active document: the main window, or the floating window of a document torn out of the well.
   The menu item always targets the main window.
2. Full screen covers the whole monitor and hides the desktop's title bar. The menu bar,
   toolbars, tool windows and status bar stay as they were †. The dock layout does not change.
3. Toggling again restores the window state it had before (normal with its previous size and
   position, or maximized). Closing the main window while in full screen saves its pre-full-screen
   placement (SH-001).

### Persistence and reset
1. On exit the layout (dock tree, sizes, floating positions, auto-hide state, toolbar positions)
   is written to `window-layout.json`.
2. Documents are not restored on next start † (no session restore).
3. Window ▸ Reset Window Layout: prompt "Are you sure you want to restore the default window
   layout for the environment?" Yes/No †. Yes applies the SH-001 default immediately; open
   documents stay open.
4. A floating window whose saved position is off-screen is moved onto the primary monitor.
5. **Save Window Layout** saves the current docking and toolbar arrangement under a unique name
   in `named-window-layouts.json`. Names are trimmed and compared without regard to case.
6. **Apply Window Layout** lists saved layouts in their managed order, or shows a disabled
   **No Saved Layouts** row. Applying a layout prompts for confirmation unless the user enabled
   **Skip confirmation when applying custom window layout**. Open documents and unsaved edits stay
   open in the primary document well.
7. **Manage Window Layouts** lets users rename, delete, or reorder entries. Save commits the
   changes to the list, and Cancel discards them. Reset Window Layout leaves the named list intact.

### Errors
A corrupt layout file is renamed to `window-layout.json.bad` and defaults are used.

## 8. Keyboard shortcuts
| Action | Shortcut |
| --- | --- |
| Close document | Ctrl+F4, Ctrl+W (tab focus; see SH-007 §7 rule 5) |
| Restore Closed Tab | Ctrl+K, Ctrl+Z |
| Close/hide current tool window | Shift+Esc |
| Next / previous document | Ctrl+F6 / Ctrl+Shift+F6 |
| Navigator (documents) | Ctrl+Tab / Ctrl+Shift+Tab |
| Navigator (tool windows) | Alt+F7 / Shift+Alt+F7 |
| Next / previous tool window or pane | Alt+F6 / Shift+Alt+F6 |
| Window (dock) menu | Alt+- |
| List of open documents | Ctrl+Alt+Down |
| Full screen | Shift+Alt+Enter |
| Focus the active document | Esc |

## 9. SQL it runs
None.

## 10. Linux adaptation
- On Wayland an application cannot position its own top-level windows. Floating windows are
  therefore created at compositor-chosen positions and their positions are not restored; size is.
  Dock previews are drawn inside the main window only. On Hyprland, dragging away from the dock
  guides opens an in-window floating host. Use Float in the tool menu to move a tool between
  monitors with the compositor.
- Ctrl+Alt+Down and Alt+F7 are often taken by desktop environments (workspace switching, window
  move). TSDM keeps the bindings but they are rebindable (DLG-010 Keyboard) and the navigator is
  also reachable with Ctrl+Tab.

## 11. Acceptance criteria
- [ ] Object Explorer can be dragged to the left, right and bottom edges and docks there with a live preview.
- [ ] The tool window menu shows Dock, Dock in Tab Group, Auto Hide, Move To New Window, ---, Close (Shift+Esc) in that order, with the current state's item disabled.
- [ ] The document tab menu shows the twelve rows of section 6 in order, with Close Other Tabs and Close Tabs to the Right disabled when only one tab is open.
- [ ] A new query tab is inserted to the left of existing tabs unless "Insert new tabs to the right" is on.
- [ ] Clicking the pushpin collapses the window to an edge tab; hovering the tab slides it out over the document well.
- [ ] Closing a tool window and choosing it in the View menu shows it at its previous dock location.
- [ ] Two query tabs can be shown side by side with New Vertical Tab Group and merged back with Move to Previous Tab Group.
- [ ] A modified document shows `*` in its tab; saving removes it.
- [ ] Layout survives restart; Reset Window Layout restores OE docked left at 300 px.
- [ ] Shift+Alt+Enter toggles full screen for any document window.
- [ ] Ctrl+Tab shows the navigator and activates the chosen document on release.
- [ ] Middle-click on a tab closes it (with save prompt if modified).

## 12. Dependencies
SH-001, SH-002, DLG-010.

## 13. Sources
- Reference captures (version 22.12): `docs/reference-captures/context-menus.md` C-TAB, C-OE-TITLEMENU, SHELL-QE-OPEN; `options.md` Environment ▸ Tabs; `results-grid.md` G-Q3-EXECUTING; `table-designer.md` T-DESIGNER.
- https://learn.microsoft.com/ssms/understand-sql-server-management-studio-windows-management
- https://learn.microsoft.com/ssms/tutorials/ssms-configuration (screenshots `windowoptions.png`, `pushpin.png`, `querytabbedoptions.png`, `verticaltabgroup.png`, `mergetabgroups.png`, `resetwindowlayout.png`)
- https://learn.microsoft.com/ssms/menu-help/options-environment-general-page
- https://learn.microsoft.com/ssms/scripting/manage-the-editor-and-view-mode
- https://learn.microsoft.com/ssms/troubleshoot/workaround-move-tabs
- https://learn.microsoft.com/ssms/template/templates-ssms (Open Containing Folder on the tab)
- https://learn.microsoft.com/ssms/release-notes-22 (rename tabs)
- https://learn.microsoft.com/ssms/rename-tabs
- Screenshot `research/screenshots/tab context menu.png`.
