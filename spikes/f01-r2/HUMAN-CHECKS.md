# Desktop acceptance session

Budget 40 minutes for both probes. Record the desktop, compositor version, scale, keyboard
layout and input method. Enter PASS or FAIL and a short observation in each candidate column.
Use a separate copy of the test document for each launch. Restart with the other backend
where a row requests both. Use the runbook's desktop commands and start with the local
SQL fixtures up. X11 clipboard, undo, native window startup, and compositor scale commands
already have automated traces.

## Session details (19 Nov 2026)

| Item | Value |
|---|---|
| Desktops | Hyprland 0.57.2 (Wayland session); KDE Plasma `plasmashell 6.8.3` (Wayland session) |
| X11 runs | Forced through XWayland with `env -u WAYLAND_DISPLAY` |
| Scale | 100% and 120% (150% and 200% not tested) |
| Keyboard | br-abnt2 keymap, X11 layout `br`, model pc105, locale pt_BR.UTF-8 |
| Input method | None (`GTK_IM_MODULE` and `XMODIFIERS` unset); dead keys through xkb compose |
| GPU | `RTX 4060 ti` |
| Screen reader | Orca; confirmed working in another app (Zen browser) |

## Results

| Minutes | IDs | Action and observable result | Rust | C# |
|---:|---|---|---|---|
| 4 | U1, U2, U7, U8 | From the editor press Alt, traverse to File → New → Query with arrows, then Escape. Hover Execute and Stop. Execute a five-second WAITFOR. Check Stop while running and at idle. Switch theme. Type Ctrl+K, pause for the hint, then Ctrl+C and inspect the comment. | FAIL (U8 only). Ctrl+K Ctrl+C chord not implemented in the prototype. U1, U2, U7 passed. | FAIL (U8 only). Ctrl+K Ctrl+C chord not implemented in the prototype. U1, U2, U7 passed. |
| 6 | U3, U4, U5 | Drag Properties below the document, then back right. Hide/pin, reveal the edge tab, interact with it, then pin again. Close normally and reopen. Record pane position and focus. Drag a tool onto another monitor and back on each backend. The Rust edge control is a prototype and its floating panes stay inside the viewport. | FAIL. No pin control in the prototype. | PARTIAL. KDE: drag-docking works on both backends. Unpin on native Wayland hides the pane until restart, then the edge tab appears; works under X11 (Avalonia Wayland backend defect). Float removes the pane without opening a window on both backends (spike defect; suspected missing Dock host-window registration). Hyprland: drag-docking failed and no edge tab appeared (tiling compositor). |
| 3 | U6 | Expand TsdmSpike → tables. Scroll and type while loading. Stop, refresh, and expand again. Check that stale results do not reappear and the document retains its text. | FAIL. Open a tab, close it, then press Stop: the old result reappears (late results not discarded). | FAIL. Same stale-result defect as Rust. Also: expanding a node not opened before makes its arrow disappear, and columns never load (lazy-loading defect in the prototype). |
| 5 | E1, E3, E4 | Type SELECT, a number, an identifier, a quoted string, a line comment and a multiline comment. Remove and replace the comment terminator. Scroll across several screenfuls, select across a viewport edge, replace, undo, redo. Check line numbers and current line. In the middle of a line invoke Ctrl+Space, Down, Enter, then type one letter. Verify location and continued focus. | FAIL (GO only). GO batch separator not implemented; rest passed. | FAIL (GO only). GO batch separator not implemented; rest passed. |
| 6 | E5, E6 | On X11 and native Wayland, start a real IME composition, move within preedit, commit once, then compose again and cancel. With an international layout type dead acute then a. Expect one á. Try a rectangular selection and insert on three lines. Record the IME and chord. | E5 PASS on native Wayland: ´a→á, ~a→ã and ç each produce one character. IME preedit not tested (no input method). E6 FAIL: no rectangular selection. | E5 PASS on native Wayland: ´a→á, ~a→ã and ç each produce one character. Dead keys under XWayland still to check. IME preedit not tested (no input method). E6 FAIL: Alt+drag selects a rectangle but copy does not work. |
| 6 | G2, G3, G4 | Run shared/session.sql. Drag the column boundary and divider between sets. Select a cell, a rectangle, a whole row, a column and Ctrl+A. Copy each and paste into a separate plain-text editor. Verify one tab between cells and one line per row on both backends. Check row numbers and the NULL background. Record the first mismatch. | FAIL. First mismatch: no column resize. | FAIL. First mismatch: result sets have a fixed height and cannot be resized individually. Copy works, but no selection highlight for a cell, a rectangle, a row (row-number click), a column or Ctrl+A; only the clicked row is highlighted. |
| 5 | P2 | On a real Wayland monitor change compositor scale from 100% to 150% to 200% with both probes open. At each scale click a cell and position the caret at a particular character. Inspect sharpness and alignment. Restore your previous scale. | PASS on native Wayland at 100% and 120%. Under XWayland at 120%, text blurs on Hyprland (compositor upscaling; `force_zero_scaling` is the workaround) and is sharp on KDE. 150% and 200% not tested. | PASS on native Wayland at 100% and 120%. Under XWayland at 120%, text blurs on Hyprland (compositor upscaling) and is sharp on KDE. 150% and 200% not tested. |
| 5 | P3 | With Orca speaking, keyboard-focus Execute, then focus the TsdmSpike node. Record the exact announcements, including role and expansion state. A visible accessible name alone is insufficient. | PARTIAL. KDE: Orca reads the current editor line on Up/Down; Execute and the TsdmSpike node are not announced (widget roles and names not exposed). Hyprland: silent. | FAIL. KDE, native Wayland and X11: nothing announced beyond Orca's own key echo; the app appears invisible to AT-SPI. Hyprland: silent. Log: `SPEECH OUTPUT: 'Leitor de tela ativado.'` … `'Leitor de tela desativado.'` with nothing between. Attributed to the spike's setup (suspects: trimmed D-Bus code, missing session-bus environment). |
| — | G1 (rerun) | Rerun the 1-million-row grid frame-time test on the real desktop GPU, outside Xvfb. | Not rerun. | PASS. Within target on the real GPU. |

A failure already present in the automated matrix stays open until a matching rerun explains
the discrepancy. Paste the completed rows and the desktop details into the draft PR.

## Outcome

No stack-level blocker was found for C#. The remaining failures are prototype gaps
or shared platform issues and are carried forward as follow-up issues:

- Float opens no window (Dock host-window registration).
- Unpin does not refresh on Avalonia's native Wayland backend.
- C# probe not exposed to AT-SPI; Orca must announce Execute and an Object Explorer node before UI work broadens.
- Late query results not discarded after a tab closes (shared design defect; add to the spec with a test).
- Two-key shortcuts (Ctrl+K Ctrl+C), GO batch splitting, grid selection highlight and result-set splitters, Object Explorer lazy loading, rectangular-selection copy.
- Still untested: IME preedit.