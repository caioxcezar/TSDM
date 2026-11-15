# SH-005 Status bar

## 1. ID & name
`SH-005` Application status bar

## 2. Purpose
The bar at the bottom edge of the main window. Shows application state text and, for text
editors, the caret position and insert mode. The colored per-editor bar with server, login,
database, elapsed time and row count is a different control, specified in QE-007.

## 3. Phase / Priority
Phase 1. Priority: must.

## 4. Layout
Full window width, 22 px high, bottom edge.

```
+--------------------------------------------------------------------------------------+
| Ready                                              | Ln 12 | Col 5 | Ch 5 |    | INS |
+--------------------------------------------------------------------------------------+
  state text (stretches)                               line    col     char   sel   mode
```

Version 22.0 of the reference app restored line and column numbers here after an earlier
version had dropped them (release notes). The panel order is `UNSPECIFIED (OQ-005)` best guess.

## 5. Controls

| Control | Type | Text | Default | Visible when | Behavior |
| --- | --- | --- | --- | --- | --- |
| State text | label, stretches | `Ready`, or a transient message | `Ready` | always | See Behavior. |
| Line | label, 70 px | `Ln <n>` | — | a text editor has focus | 1-based caret line. |
| Column | label, 70 px | `Col <n>` | — | same | 1-based visual column; a tab counts as its display width. |
| Character | label, 70 px | `Ch <n>` | — | same | 1-based character index in the line; a tab counts as 1. |
| Selection | label, 90 px | `Sel <chars>` † | empty | selection not empty | Number of selected characters. |
| Edit mode | label, 40 px | `INS` / `OVR` | `INS` | a text editor has focus | Toggled with the Insert key. |

## 6. Menus & context menus
None.

## 7. Behavior
1. **State text** values:

   | Situation | Text |
   | --- | --- |
   | Idle | `Ready` |
   | Hovering a menu item or toolbar button | that command's one-line description † |
   | File saved | `Item(s) Saved` † (reverts to `Ready` after 5 s) |
   | Incremental search active | `Incremental Search: <typed text>` |
   | Background operation (tree expanding, scripting, wizard running) | operation text, e.g. `Expanding Databases...`, `Scripting...` † |
   | Chord shortcut started | `(Ctrl+K) was pressed. Waiting for second key of chord...` † |
   | Chord second key not bound | `The key combination (Ctrl+K, Ctrl+Q) is not a command.` † |

2. Caret panels update on every caret move, at most once per animation frame.
3. Double-clicking the Ln/Col/Ch panels opens Go To Line (Ctrl+G) †.
4. When no text editor has focus, the caret panels and mode panel are empty but keep their width.
5. The status bar never shows server or database information; that belongs to QE-007.

## 8. Keyboard shortcuts
Insert toggles INS/OVR. Ctrl+G opens Go To Line.

## 9. SQL it runs
None.

## 10. Linux adaptation
None.

## 11. Acceptance criteria
- [ ] The bar shows `Ready` on startup.
- [ ] Moving the caret in a query editor updates Ln/Col/Ch; a tab character at column 1 with tab size 4 puts the next character at `Col 5`, `Ch 2`.
- [ ] Pressing Insert switches `INS` to `OVR` and typed characters overwrite.
- [ ] Pressing Ctrl+K shows the waiting-for-chord text; a valid second key clears it.
- [ ] Focusing Object Explorer blanks the caret panels.
- [ ] The application status bar keeps its theme color regardless of any custom connection color.

## 12. Dependencies
SH-001, QE-002.

## 13. Sources
- https://learn.microsoft.com/ssms/release-notes-22 (line/column numbers in status bar)
- https://learn.microsoft.com/ssms/scripting/status-bar-database-engine-query-editor (distinguishes the editor status bar)
- https://learn.microsoft.com/ssms/scripting/search-an-active-document-incrementally
