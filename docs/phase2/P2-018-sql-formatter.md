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

Captured version 22.12 pages (`options.md` SQL Formatter): Alignment, Formatting, General,
Indentation, Multiline, New Line, Spacing. Each page starts with a `Preview:` box (`Select a
setting to see examples of how its values format T-SQL.`) that shows sample code for the focused
setting; each setting has a one-line description.

| Page | Settings (captured default) |
| --- | --- |
| General | `SQL version` (`SQL Server 2025 (170)`), `SQL engine` (`All`; info `Parses syntax supported by either standalone SQL Server or Azure SQL Database.`) |
| Alignment | `Align clause bodies` (on), `Align column definition fields` (on), `Align set clause item` (on), `Clause body alignment` (`Aligned`) |
| Formatting | `Format on save` (off), `AS keyword on own line` (on), `Keyword casing` (`UPPERCASE`), `Built-in function casing` (`Preserve`), `Terminate block statements` (off), `Preserve comments` (on), `Comma placement` (`Trailing`), `Leading comma space count` (1), further rows not captured † |
| Indentation | `Indent set clause` (off), `Indentation size` (4), `Indent view body` (off), `Indentation mode` (`Spaces`) |
| Multiline | `Multiline insert sources list`, `… insert targets list`, `… select elements list`, `… set clause items`, `… view columns list`, `… where predicates list`, `Multiline GROUP BY elements list`, `… HAVING predicates list`, `… ORDER BY elements list`, `… PARTITION BY elements list`, … (all on) |
| New Line | `New line before closing parenthesis in multiline list` (on), `… before from clause` (on), `… before group by clause` (on), `… before having clause` (on), `… before join clause` (on), `New line after JOIN keyword` (on), `… before ON clause` (on), `… before offset clause` (on), `… before opening parenthesis in multiline list` (off), `… before order by clause` (on), … |
| Spacing | `Space between data type and parameters` (on), `Space between parameters in data type` (on) |

There is no `Paths` page in 22.12. The `.editorconfig` key names stay as documented.

**TSDM pages (P-64).** The Options pages list only the settings the formatter applies, with the
captured labels, descriptions and defaults. Each one has its documented `.editorconfig` key:

| Page | Setting (`.editorconfig` key) |
| --- | --- |
| Alignment | Align clause bodies (`align_clause_bodies`) |
| Formatting | Format on save (`format_on_save`), AS keyword on own line (`as_keyword_on_own_line`), Keyword casing (`keyword_casing`: `UPPERCASE`, `lowercase`, `PascalCase` †), Comma placement (`comma_placement`: `Trailing`, `Leading`), Leading comma space count (`leading_comma_space_count`, 0–1) |
| General | SQL version (`sql_version`, `Sql80` … `Sql170`; shown as `SQL Server 2025 (170)` … `SQL Server 2000 (80)` †) |
| Indentation | Indentation size (`indentation_size`, 1–8), Indentation mode (`indentation_mode`) |
| Multiline | select elements, set clause items, where predicates, GROUP BY, HAVING, ORDER BY lists (`multiline_*`) |
| New Line | before from, group by, having, join, ON, offset, order by, where clause (`new_line_before_*`) |
| Spacing | Space between data type and parameters (`space_between_data_type_and_parameters`), Space between parameters in data type (`space_between_parameters_in_data_type`) |

The other captured or documented settings are not offered yet, and their keys are ignored. These include SQL engine, Clause body alignment, Align column definition fields, Align set clause item, Built-in function casing, Terminate block statements, Preserve comments, Indent set clause, Indent view body, the insert, view, PARTITION BY, IN, procedure parameter, nested call and WITH option multiline lists, and the parenthesis, JOIN keyword, output and window new-line rows.

## 6. Menus & context menus
`Format SQL` in the editor context menu and Edit ▸ Advanced.

## 7. Behavior
1. With a selection, only the selection is formatted; otherwise the whole document (documented).
2. The formatter parses the text; if it cannot parse, nothing changes and the status bar says
   "Format SQL: the script contains syntax errors" †.
3. Comments are preserved; batch separators stay on their own lines.
4. **Format on save** (setting, default false): formatting runs before each save of a named
   `.sql` file (documented). TSDM formats the whole document as one undo step after the file is
   chosen, so the first Save As of a new query is included. If the text does not parse, the file
   is saved unformatted. `format_on_save` in `.editorconfig` overrides the setting.
5. **.editorconfig**: keys under `[*.sql]` in an `.editorconfig` found in the file's folder or
   its parents override the TSDM settings (documented precedence). TSDM follows the EditorConfig
   rules: the search stops at a file with `root = true`, nearer files and later sections win,
   and unknown keys or invalid values are ignored. The files are read again at each format, so
   edits apply without a restart. Unsaved queries use the settings only.
6. Formatting is one undo step.
7. **Layout (TSDM best guess †, OQ-048).** The reference's output was not captured. TSDM keeps every
   token and comment and rebuilds only the whitespace between them:
   - Keywords take the Keyword casing setting. Identifiers, including built-in function names, keep
     their spelling, which matches Built-in function casing `Preserve`.
   - Each statement starts a line. `FROM`, `WHERE`, `GROUP BY`, `HAVING`, `ORDER BY`, `OFFSET`,
     joins, `UNION`/`EXCEPT`/`INTERSECT`, `SET` (UPDATE) and `VALUES` / the `SELECT` of an INSERT
     start lines at the statement's indentation. `ON` hangs one indent deeper.
   - SELECT, SET, GROUP BY, ORDER BY and VALUES lists put one item per line with trailing commas.
     With Comma placement `Leading`, the comma starts the item's line, followed by Leading comma
     space count spaces, and the items stay aligned (the comma sits to their left). If a comment
     follows a comma directly, that comma stays trailing so comments keep their place.
     Top-level `AND`/`OR` of WHERE and HAVING start lines. Both align with the first item (Align
     clause bodies).
   - A subquery or CTE body opens a new line after `(`, is indented one level from the line
     holding `(`, and its `)` returns to that line's indentation.
   - BEGIN … END and TRY/CATCH bodies, and IF/ELSE/WHILE bodies that are not blocks, are indented
     one level. `ELSE IF` stays on one line. With AS keyword on own line, the `AS` of a procedure,
     function, view or trigger stands alone.
   - Other line breaks from the original text are kept and re-indented. Blank lines collapse to one.
   - Spacing applies to parameterized data types: `decimal (10, 2)` by default, and
     `decimal(10,2)` with both Spacing settings off. Data type names are identifiers and keep
     their spelling.
   - A selection keeps the indentation of the line it starts on.
8. ScriptDom parses the text (ADR-0003) with the grammar chosen by SQL version (default 170). Scripts it rejects are left unchanged under rule 2.
   These include `GO n` repeat counts and custom batch separators †.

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
- Reference captures (version 22.12): `docs/reference-captures/options.md` SQL Formatter (all seven pages); `menus.md` M-EDIT-ADVANCED-QE; `context-menus.md` C-EDITOR (Format SQL Ctrl+K, Ctrl+Q).
- https://learn.microsoft.com/ssms/scripting/format-t-sql
- https://learn.microsoft.com/ssms/release-notes-22 (22.7 preview, 22.10 general availability)
