# Desktop acceptance session

Budget 40 minutes for both probes. Record the desktop, compositor version, scale, keyboard
layout and input method. Enter PASS or FAIL and a short observation in each candidate column.
Use a separate copy of the test document for each launch. Restart with the other backend
where a row requests both. Use the runbook's desktop commands and start with the local
SQL fixtures up. X11 clipboard, undo, native window startup, and compositor scale commands
already have automated traces.

| Minutes | IDs | Action and observable result | Rust | C# |
|---:|---|---|---|---|
| 4 | U1, U2, U7, U8 | From the editor press Alt, traverse to File → New → Query with arrows, then Escape. Hover Execute and Stop. Execute a five-second WAITFOR. Check Stop while running and at idle. Switch theme. Type Ctrl+K, pause for the hint, then Ctrl+C and inspect the comment. | | |
| 6 | U3, U4, U5 | Drag Properties below the document, then back right. Hide/pin, reveal the edge tab, interact with it, then pin again. Close normally and reopen. Record pane position and focus. Drag a tool onto another monitor and back on each backend. The Rust edge control is a prototype and its floating panes stay inside the viewport. | | |
| 3 | U6 | Expand TsdmSpike → tables. Scroll and type while loading. Stop, refresh, and expand again. Check that stale results do not reappear and the document retains its text. | | |
| 5 | E1, E3, E4 | Type SELECT, a number, an identifier, a quoted string, a line comment and a multiline comment. Remove and replace the comment terminator. Scroll across several screenfuls, select across a viewport edge, replace, undo, redo. Check line numbers and current line. In the middle of a line invoke Ctrl+Space, Down, Enter, then type one letter. Verify location and continued focus. | | |
| 6 | E5, E6 | On X11 and native Wayland, start a real IME composition, move within preedit, commit once, then compose again and cancel. With an international layout type dead acute then a. Expect one á. Try a rectangular selection and insert on three lines. Record the IME and chord. | | |
| 6 | G2, G3, G4 | Run shared/session.sql. Drag the column boundary and divider between sets. Select a cell, a rectangle, a whole row, a column and Ctrl+A. Copy each and paste into a separate plain-text editor. Verify one tab between cells and one line per row on both backends. Check row numbers and the NULL background. Record the first mismatch. | | |
| 5 | P2 | On a real Wayland monitor change compositor scale from 100% to 150% to 200% with both probes open. At each scale click a cell and position the caret at a particular character. Inspect sharpness and alignment. Restore your previous scale. | | |
| 5 | P3 | With Orca speaking, keyboard-focus Execute, then focus the TsdmSpike node. Record the exact announcements, including role and expansion state. A visible accessible name alone is insufficient. | | |

A failure already present in the automated matrix stays open until a matching rerun explains
the discrepancy. Paste the completed rows and the desktop details into the draft PR.
