# SH-005 Status bar

## 1. ID & name
`SH-005` Application status bar

## 2. Purpose
The bar at the bottom edge of the main window. Shows application state text and notifications.
Caret position, line endings and encoding are shown in each editor's margin bar (QE-002 §4.1);
server, login, database, elapsed time and row count are in the query status bar (QE-007).

## 3. Phase / Priority
Phase 1. Priority: must.

## 4. Layout
Full window width, 22 px high, bottom edge. Version 22 screenshots
(`research/screenshots/screenshot_20261116_004745.png`, `color-theme-options.png`,
`unified-settings.gif`) show only a state text on the left and a notification bell on the right
(plus a source-control picker, which is out of scope):

```
+--------------------------------------------------------------------------------------+
| 🗨 Ready                                                                         🔔  |
+--------------------------------------------------------------------------------------+
  state text (stretches)                                                   notifications
```

Version 22.0 release notes say line and column numbers were "reinstated in the status bar";
the screenshots place them in the editor's margin bar, so TSDM puts them there.

## 5. Controls

| Control | Type | Text | Default | Visible when | Behavior |
| --- | --- | --- | --- | --- | --- |
| State text | icon + label, stretches | `Ready`, or a transient message | `Ready` | always | See Behavior. |
| Notifications | icon button | bell; badge with the count of unread notifications | no badge | always | Opens a notification panel listing background events (wizard finished, connection lost, long operation completed) with timestamps and a `Clear all` link. |

Option "Show status bar" (DLG-010 ▸ Environment ▸ General, default on; version 22 setting)
hides the whole bar.

## 6. Menus & context menus
None.

## 7. Behavior
1. **State text** values:

   | Situation | Text |
   | --- | --- |
   | Idle | `Ready` |
   | Incremental search active | `Incremental Search: <typed text>`; `Incremental Search: <text> (not found)` when nothing matches (documented) |
   | File saved | `Item(s) Saved` † (reverts to `Ready` after 5 s) |
   | Background operation (tree expanding, query running, dialog loading) | stays `Ready`; progress is shown where the work happens (Object Explorer node text `Databases (expanding...)`, editor status bar `Executing query...`, dialog Progress panel) — observed in OE-TREE and G-Q3-EXECUTING |
   | Chord shortcut started | `(Ctrl+K) was pressed. Waiting for second key of chord...` † |
   | Chord second key not bound | `The key combination (Ctrl+K, Ctrl+J) is not a command.` † |

2. Messages marked † are `UNSPECIFIED (OQ-005)`; only the incremental-search texts are
   documented.
3. A notification is added when a background task finishes while its window is not focused, and
   when a connection drops.
4. The application status bar never shows server or database information; that belongs to
   QE-007.
5. While a chord is pending or just failed, its message replaces the other state texts; when
   the chord ends the bar returns to the message underneath (for example an active incremental
   search). A file saved during a search ends the search text and shows `Item(s) Saved`.
6. Opening the notification panel marks every notification read and removes the badge;
   `Clear all` removes them from the list.
7. Update notice (S-38, AppImage and Windows portable builds only; SH-002 §10) †: when the
   startup check finds a newer stable release, a full-width bar appears just above the status bar
   with `TSDM <version> is available.` and the buttons `View release` (opens the release page in
   the default browser), `Skip this version` (no notice for that version again, across restarts;
   a later release shows one) and `Dismiss` (hides it until the next launch). It does not take
   focus and is announced politely to screen readers. A failed check (offline, a timeout, HTTP
   errors, rate limits, a bad payload) shows nothing and is written only to the `-log` activity log.

## 8. Keyboard shortcuts
None.

## 9. SQL it runs
None.

## 10. Linux adaptation
Notifications are in-app. Optionally (setting `Use desktop notifications`, default off) they are
also sent through the freedesktop notification service.

## 11. Acceptance criteria
- [ ] The bar shows `Ready` and a bell icon on startup.
- [ ] Starting incremental search shows `Incremental Search: ` followed by the typed text; a miss appends `(not found)`.
- [ ] Pressing Ctrl+K shows the waiting-for-chord text; a valid second key clears it.
- [ ] A Generate Scripts run that finishes while another window is focused adds a notification and a badge.
- [ ] Unchecking "Show status bar" hides the bar immediately.
- [ ] The application status bar keeps its theme color regardless of any custom connection color.

## 12. Dependencies
SH-001, QE-002.

## 13. Sources
- Reference captures (version 22.12): `docs/reference-captures/context-menus.md` C-DATABASES (expanding suffix), `results-grid.md` G-Q3-EXECUTING (main status bar stays Ready).
- https://learn.microsoft.com/ssms/release-notes-22 (line/column numbers in status bar)
- https://learn.microsoft.com/ssms/scripting/search-an-active-document-incrementally (status bar texts)
- https://learn.microsoft.com/ssms/scripting/status-bar-database-engine-query-editor (distinguishes the editor status bar)
- Screenshots in `research/screenshots/`: `screenshot_20261116_004745.png`, `color-theme-options.png`, `unified-settings.gif`, `sql-server-management-studio-22-preview-008.png` ("Show status bar" setting).
