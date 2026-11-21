# RS-001 Results grid

## 1. ID & name
`RS-001` Results grid

## 2. Purpose
The read-only grid that displays one result set: headers, row numbers, cell rendering by data
type, NULL display, selection model, column resizing, and navigation.

## 3. Phase / Priority
Phase 1. Priority: must.

## 4. Layout
From the reference screenshot:

```
+----+------------+---------+---------------+-----------------------------+
|    | CustomerId | Name    | Location      | Email                       |  header row
+----+------------+---------+---------------+-----------------------------+
| 1  | ▓1▓▓▓▓▓▓▓▓ | Orlando | Australia     | NULL                        |  ▓ = current cell (dotted focus rect,
| 2  | 2          | Keith   | India         | keith0@adventure-works.com  |      selection color)
| 3  | 3          | Donna   | Germany       | donna0@adventure-works.com  |
| 4  | 4          | Janet   | United States | janet1@adventure-works.com  |
+----+------------+---------+---------------+-----------------------------+
```

- Top-left corner cell: empty; clicking it selects all.
- Row header column: 1-based row number, gray background, width fits the largest number.
- Column headers: column name as returned; unnamed columns show `(No column name)`.
- Grid lines: thin light gray, horizontal and vertical.
- Font: "Grid Results" setting (DLG-010 Fonts and Colors); default the UI font at 9 pt †.
- Row height: font height + 6 px, single line per row.
- The grid does not stretch the last column; empty space to the right is blank (as in the
  screenshot).

Selection, NULL styling, sizing, value formats and the context menu were captured from version
22.12 (`docs/reference-captures/results-grid.md`, G-*). Row height ≈ 19 px at 100 % scaling;
header row the same height, gray background, plain (not bold) left-aligned text. After execution
the current cell is row 1, column 1, drawn with a dotted focus rectangle and no fill.

## 5. Controls

| Element | Behavior |
| --- | --- |
| Column header | Click selects the whole column. Drag the right edge to resize. Double-click the right edge auto-fits to the widest value among loaded rows (max 600 px †). Tooltip shows the column's data type (version 22.6 added this), e.g. `nvarchar(50), null`. No sorting. |
| Row header | Click selects the whole row; drag selects a range of rows. |
| Corner | Selects all cells. |
| Cell | Click sets the current cell and selects it. Read-only. Tooltip with the full value when truncated. |
| Hyperlink cell | `xml` values (and, per the option, JSON text) are rendered as underlined links; click opens the content in a new document tab (XML/JSON viewer with formatting and folding, read-only until saved). Details in "Hyperlink cells" below. |

### Hyperlink cells
- Which values link: every non-NULL `xml` value; every non-NULL value of the native `json` type †;
  and, while "Display JSON in text columns as Hyperlink" is on (DLG-010 Results to Grid, default
  on; setting `queryResults.grid.displayJsonAsHyperlink`), a `char`, `varchar`, `nchar`,
  `nvarchar`, `text` or `ntext` value that is one complete JSON object or array. An editor takes
  the option when it opens (QE-008 Grid "JSON as link").
- Drawing: the link color (light theme blue `#0000FF`; dark theme light blue † `#7FB2FF`),
  underlined. The pointer shows a hand over a link cell.
- Opening: a left click without modifiers, released on the cell it was pressed on, or Enter on the
  current cell. The cell also becomes current. Each opening adds a new tab.
- Viewer tab: titled with the column name, a counter that runs over the session and `.xml` or
  `.json` (`Profile1.xml`, `Settings2.json`) †; an unnamed column gives `XML1.xml` or `JSON1.json` †.
  `/`, `\` and control characters in the name become `_`. The tab shows the complete value,
  indented by two spaces per level (XML may be a fragment), with syntax coloring from the theme
  palette, line numbers and folding of multi-line elements, comments, CDATA, objects and arrays. A
  value that does not parse appears unchanged. The text is read-only. Save / Save As write it to a
  chosen file (UTF-8 with signature, LF), after which the tab shows the file name. Editing a saved
  viewer is not implemented yet: the text stays read-only after Save.

### Initial column width
Fitted to the wider of the header text and the values, capped at about 260 px (G-Q1: `Notes`
≈ 250 px and `Profile` ≈ 262 px were capped; `RowGuid` ≈ 235 px and the 34-character binary
value ≈ 228 px fitted). TSDM rule: `min(max(header width, widest value in the first 100 rows) +
12 px padding, 260 px)`. Widths are not remembered between executions.

### Cell rendering by type
| Type | Rendering |
| --- | --- |
| NULL (any type) | the text `NULL` in the normal text color on a pale yellow background (light theme, G-Q1); dark theme: dark olive † (not captured). An empty string is an empty white cell. While a NULL cell is selected the selection fill replaces the yellow; the current cell of a grid that has not been clicked keeps a white background |
| char, varchar, nchar, nvarchar, text, ntext | as-is, single line; each CR, LF and TAB shown as one space; text wider than the column ends with `...`; `char(n)` keeps its trailing pad spaces; values are truncated at "Maximum Characters Retrieved — Non XML data" (65535) |
| int family, decimal, numeric | invariant format, no thousands separators, `.` decimal point, full scale for decimal (`0.1250`, `12.5000`); left-aligned like every cell |
| money, smallmoney | the **user's locale decimal separator**, no grouping, at least two and at most four decimals (`1234,56`, `0,00`, `99999,9999`, `-1234,50` on a pt-BR system) |
| float, real | locale decimal separator, shortest round-trip form (`1234567,891`, `1,5` on pt-BR) |
| bit | `0` / `1` |
| date | `yyyy-MM-dd` |
| time(n) | `HH:mm:ss.fffffff` trimmed to scale |
| datetime | `yyyy-MM-dd HH:mm:ss.fff` |
| smalldatetime | `yyyy-MM-dd HH:mm:ss` |
| datetime2(n) | `yyyy-MM-dd HH:mm:ss.fffffff` to scale |
| datetimeoffset(n) | as datetime2 + ` +hh:mm` |
| uniqueidentifier | upper-case hyphenated |
| binary, varbinary, image, rowversion | `0x` + upper-case hex in full (`0x89504E47…`, `0x00FF`; empty value `0x`) |
| xml | blue underlined hyperlink showing the XML text on one line as serialized by the engine (`<a b="1" />`), cut at the column width |
| sql_variant | rendering of the underlying value (`42`) |
| hierarchyid | canonical string `/1/2/` † |
| geography, geometry | hex of the serialized value † |
| vector | text form † |
| json (newer engines) | text form, drawn as a hyperlink like `xml` † |

## 6. Menus & context menus
Right-click in the grid (G-Q1-CELL-CTX). The same menu opens on a cell, a row header, a column
header and the corner; access keys are `Cop&y`, `Select &All`, `Sa&ve Results As...`,
`Page Set&up...`, `&Print...`:

| # | Item | Shortcut | Enabled when |
| --- | --- | --- | --- |
| 1 | Copy | Ctrl+C | selection not empty |
| 2 | Copy with Headers | Ctrl+Shift+C | selection not empty |
| 3 | Select All | Ctrl+A | grid has cells |
| --- | | | |
| 4 | Save Results As... | | grid has columns |
| --- | | | |
| 5 | Page Setup... | | always |
| 6 | Print... | Ctrl+P (not displayed in the reference menu) | always |

Details of items 1–4: RS-002. Version 22.0 added zoom for grid results (release notes; animation
`research/screenshots/Zoom results grid GIF.gif` shows the results pane's own `100 % ▾` box
under the grid). Ctrl+wheel over a grid or the zoom box changes the grid's scale for that editor
(50–400 %, TSDM range).

## 7. Behavior

### Selection model
1. A selection is a set of rectangular cell ranges.
2. Click: single cell (light-blue fill plus dotted focus rectangle). Drag: rectangular range.
   Shift+click: range from the anchor; the anchor keeps the dotted rectangle (G-SEL).
   Ctrl+click / Ctrl+drag: add a range (non-contiguous selection) †.
3. Column header click selects the whole column and does not sort; row header click selects the
   whole row; the header cell itself is not highlighted (G-SEL-ROW, G-SEL-COL). Ctrl+click adds
   columns or rows and Shift+click selects a range of them †.
4. Keyboard: arrows move the current cell; Shift+arrows extend; Ctrl+A all; Ctrl+Home/End first/
   last cell; Home/End first/last column in row; PageUp/PageDown by page; Ctrl+Space column;
   Shift+Space row.
5. Selected cells use a light-blue fill with unchanged black text (not the dark system
   highlight); when the grid loses focus the selection
   stays visible in a muted color (a version 22.12 fix concerns exactly the readability of NULL
   cells in an unfocused, selected state in the dark theme).

### Data loading
1. Rows stream in during execution (QE-006). Scrolling is virtualized; any row count is
   supported.
2. The vertical scrollbar reflects the rows received so far and grows.
3. Cell text is materialized on demand from the row store.

### Large values
Values beyond the retrieve limit are truncated silently at the limit; the tooltip (first 2,000
chars †) ends with `…`. XML is limited by the XML option (2 MB default).

### Multiple grids
All result sets of an execution are stacked vertically inside the single `Results` tab, each
with its own header row, row numbers starting at 1 and horizontal scroll bar; the pane height is
divided equally between them and thin splitters separate them (G-Q2-RESULT). Each result set
has an independent grid with its own selection; only the focused grid's
selection is used by Copy. Ctrl+A selects all cells of the focused grid only.

### Empty states
- Zero rows: header row only, no placeholder text (G-Q2-RESULT).
- Zero columns cannot occur.

### No editing
Cells cannot be edited (editing is OE-007's grid).

### Printing
Prints the focused grid with headers, using the Printer font; columns that do not fit a page
width continue on following pages †.

## 8. Keyboard shortcuts
See §7 Selection; plus Ctrl+C, Ctrl+Shift+C, Ctrl+A, Ctrl+P, F6 (back to editor), Shift+F10
(context menu).

## 9. SQL it runs
None.

## 10. Linux adaptation
Selecting cells does **not** set the primary selection (grids can be huge); only explicit Copy
writes to the clipboard.

"The user's locale decimal separator" for `money`, `smallmoney`, `float` and `real` is the
numeric locale: `LC_ALL`, else `LC_NUMERIC`, else `LANG` (the POSIX order; `C`/`POSIX` give `.`).
This mirrors the reference app's Windows regional format, which is separate from the display
language, so a desktop with an English UI and pt-BR formats shows `1234,56`. Only the number
format changes; dates in results stay invariant as in §5.

## 11. Acceptance criteria
- [ ] A result set shows a header row with column names, a numbered row header starting at 1, and thin grid lines.
- [ ] An expression without alias shows `(No column name)`.
- [ ] NULL values display as `NULL` on a tinted background and are visibly different from the string `'NULL'`.
- [ ] Dragging a column border resizes it; double-clicking the border auto-fits.
- [ ] Clicking a column header selects the column; clicking the corner selects everything.
- [ ] Shift+click and Ctrl+click build range and multi-range selections.
- [ ] `datetime` values display as `yyyy-MM-dd HH:mm:ss.fff` regardless of locale; `varbinary` as `0x…` hex; `money` and `float` use the locale decimal separator and `decimal` always uses `.`.
- [ ] Column widths fit their content up to about 260 px; longer text ends with `...` and CR/LF/TAB inside a value show as spaces.
- [ ] Three result sets from one batch appear as three stacked grids in one Results tab, an empty result set showing only its header row.
- [ ] An `xml` value is shown as a link and opens in a new tab when clicked.
- [ ] Hovering a column header shows its data type.
- [ ] A 1,000,000-row result scrolls smoothly from first to last row.
- [ ] Cells cannot be edited.
- [ ] The grid's font follows the "Grid Results" font setting for editors opened after the change.

## 12. Dependencies
QE-006, RS-002, DLG-010.

## 13. Sources
- Reference captures (version 22.12, 2026-11-16): `docs/reference-captures/results-grid.md` G-Q1-RESULT-LEFT, G-Q1-RESULT-RIGHT, G-Q1-CELL-CTX, G-ROWHDR-CTX, G-COLHDR-CTX, G-CORNER-CTX, G-SEL-ROW, G-SEL-COL, G-Q2-RESULT, G-Q2-SELECTALL, G-Q3-RESULT.
- https://learn.microsoft.com/ssms/quickstarts/ssms-connect-query-sql-server (screenshots `query-results.png`, `results.png`)
- https://learn.microsoft.com/ssms/menu-help/options-environment-fonts-and-colors-page (Grid Results)
- https://learn.microsoft.com/ssms/scripting/xml-editor-sql-server-management-studio (XML opened from results)
- https://learn.microsoft.com/ssms/scripting/print-code-and-results
- https://learn.microsoft.com/ssms/release-notes-22 (data type tooltip, zoom, JSON viewing, NULL readability fix)
- Screenshots in `research/screenshots/`: `Grid Results and GitHub Copilot.png`, `Zoom results grid GIF.gif`, `results grid focus editor scroll.gif`, `sql-server-table-output-of-xml-data.png`.
