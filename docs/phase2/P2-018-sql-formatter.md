# P2-018 SQL formatter

## 1. ID & name
`P2-018` Format SQL

## 2. Purpose
Reformats T-SQL in the editor on demand or on save, according to configurable style settings and
optional per-folder `.editorconfig` overrides (version 22.7+ feature of the reference).

## 3. Phase / Priority
Phase 2. Priority: should.

## 4. Layout
No window. Entry points (documented): editor context menu `Format SQL`, Edit ▸ Advanced ▸
`Format SQL`, shortcut Ctrl+K, Ctrl+Q. Settings in DLG-010 ▸ SQL Formatter.

## 5. Controls
Settings (documented subcategories and a sample of documented keys; full key list in the source
page, saved in `research/live/ssms_scripting_format-t-sql.txt`):

| Subcategory | Examples (default) |
| --- | --- |
| General | Target SQL version (`Sql170`), engine type (`All`) |
| Alignment | Align clause bodies (true), Align column definition fields (true), Align SET clause items (true), Clause body alignment (`Aligned` / `Indented`) |
| Formatting | AS keyword on own line (true), Built-in function casing (`Preserve` / Uppercase / Lowercase / PascalCase), Column alias style (`Preserve` / AsKeyword / EqualsSign), Comma placement (`Trailing` / Leading), Format on Save (false), keyword and identifier casing, semicolons |
| Indentation | Indent size, tabs vs spaces |
| Multiline, New Line, Spacing, Paths | Line breaks for `FROM`, `WHERE`, `JOIN`/`ON`, spacing around operators |

## 6. Menus & context menus
`Format SQL` in the editor context menu and Edit ▸ Advanced.

## 7. Behavior
1. With a selection, only the selection is formatted; otherwise the whole document (documented).
2. The formatter parses the text; if it cannot parse, nothing changes and the status bar says
   "Format SQL: the script contains syntax errors" †.
3. Comments are preserved; batch separators stay on their own lines.
4. **Format on save** (setting, default false): formatting runs before each save of a named
   `.sql` file (documented).
5. **.editorconfig**: keys under `[*.sql]` in an `.editorconfig` found in the file's folder or
   its parents override the TSDM settings (documented precedence).
6. Formatting is one undo step.

## 8. Keyboard shortcuts
Ctrl+K, Ctrl+Q.

## 9. SQL it runs
None (client-side parser).

## 10. Linux adaptation
The reference uses an open-source .NET T-SQL parser. TSDM needs a parser that runs in its own
stack; the setting keys are kept identical so `.editorconfig` files are shared between the two
tools.

## 11. Acceptance criteria
- [ ] Ctrl+K, Ctrl+Q with no selection reformats the whole document; with a selection only the selection.
- [ ] Setting Comma placement to Leading puts commas at the start of lines in SELECT lists.
- [ ] An `.editorconfig` with `comma_placement = leading` under `[*.sql]` overrides the TSDM setting for files in that folder.
- [ ] With Format on Save on, saving a named file formats it first.
- [ ] A script with a syntax error is left unchanged and the user is told why.
- [ ] One Ctrl+Z undoes a format.

## 12. Dependencies
QE-001, QE-002, DLG-010.

## 13. Sources
- https://learn.microsoft.com/ssms/scripting/format-t-sql
- https://learn.microsoft.com/ssms/release-notes-22 (22.7 preview, 22.10 general availability)
