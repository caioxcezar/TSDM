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

Selection, NULL styling, sizing rules and the context menu are not described in the source
snapshot: `UNSPECIFIED (OQ-018)`, best guess where marked †.

## 5. Controls

| Element | Behavior |
| --- | --- |
| Column header | Click selects the whole column. Drag the right edge to resize. Double-click the right edge auto-fits to the widest value among loaded rows (max 600 px †). Tooltip shows the column's data type (version 22.6 added this), e.g. `nvarchar(50), null`. No sorting. |
| Row header | Click selects the whole row; drag selects a range of rows. |
| Corner | Selects all cells. |
| Cell | Click sets the current cell and selects it. Read-only. Tooltip with the full value when truncated. |
| Hyperlink cell | `xml` values (and, per the option, JSON text) are rendered as underlined links; click opens the content in a new document tab (XML/JSON viewer with formatting and folding, read-only until saved). |

### Initial column width †
`min(max(header text width, widest value in the first 100 rows), 300 px) + 12 px padding`.
Widths are not remembered between executions.

### Cell rendering by type
| Type | Rendering |
| --- | --- |
| NULL (any type) | the text `NULL`; cell background pale yellow (light theme) / dark olive (dark theme) † so NULL is distinguishable from the string 'NULL' |
| char, varchar, nchar, nvarchar, text, ntext | as-is, single line; CR/LF and tabs shown as spaces; truncated at "Maximum Characters Retrieved — Non XML data" (65535) |
| int family, decimal, numeric, money, float, real | invariant format, no thousands separators, `.` decimal point; left-aligned †; float uses shortest round-trip form |
| bit | `0` / `1` |
| date | `yyyy-MM-dd` |
| time(n) | `HH:mm:ss.fffffff` trimmed to scale |
| datetime | `yyyy-MM-dd HH:mm:ss.fff` |
| smalldatetime | `yyyy-MM-dd HH:mm:ss` |
| datetime2(n) | `yyyy-MM-dd HH:mm:ss.fffffff` to scale |
| datetimeoffset(n) | as datetime2 + ` +hh:mm` |
| uniqueidentifier | upper-case hyphenated |
| binary, varbinary, image, rowversion | `0x` + upper-case hex, truncated like strings |
| xml | hyperlink showing the XML text on one line |
| sql_variant | rendering of the underlying value |
| hierarchyid | canonical string `/1/2/` † |
| geography, geometry | hex of the serialized value † |
| vector, json (newer engines) | text form † |

## 6. Menus & context menus
Right-click in the grid † (order follows the reference's well-known menu; items for dropped
features omitted):

| # | Item | Shortcut | Enabled when |
| --- | --- | --- | --- |
| 1 | Copy | Ctrl+C | selection not empty |
| 2 | Copy with Headers | Ctrl+Shift+C | selection not empty |
| 3 | Select All | Ctrl+A | grid has cells |
| --- | | | |
| 4 | Save Results As... | | grid has columns |
| --- | | | |
| 5 | Page Setup... | | always |
| 6 | Print... | Ctrl+P | always |

Details of items 1–4: RS-002. Version 22.0 added zoom for grid results (release notes; animation
`research/screenshots/Zoom results grid GIF.gif` shows the results pane's own `100 % ▾` box
under the grid). Ctrl+wheel over a grid or the zoom box changes the grid's scale for that editor
(50–400 %, TSDM range).

## 7. Behavior

### Selection model †
1. A selection is a set of rectangular cell ranges.
2. Click: single cell. Drag: rectangular range. Shift+click: range from the anchor.
   Ctrl+click / Ctrl+drag: add a range (non-contiguous selection).
3. Column header click selects the column; Ctrl+click adds columns; Shift+click selects a column
   range. Same for row headers.
4. Keyboard: arrows move the current cell; Shift+arrows extend; Ctrl+A all; Ctrl+Home/End first/
   last cell; Home/End first/last column in row; PageUp/PageDown by page; Ctrl+Space column;
   Shift+Space row.
5. Selected cells use the system selection colors; when the grid loses focus the selection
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
Each result set has an independent grid with its own selection; only the focused grid's
selection is used by Copy. Ctrl+A selects all cells of the focused grid only.

### Empty states
- Zero rows: headers only.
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

## 11. Acceptance criteria
- [ ] A result set shows a header row with column names, a numbered row header starting at 1, and thin grid lines.
- [ ] An expression without alias shows `(No column name)`.
- [ ] NULL values display as `NULL` on a tinted background and are visibly different from the string `'NULL'`.
- [ ] Dragging a column border resizes it; double-clicking the border auto-fits.
- [ ] Clicking a column header selects the column; clicking the corner selects everything.
- [ ] Shift+click and Ctrl+click build range and multi-range selections.
- [ ] `datetime` values display as `yyyy-MM-dd HH:mm:ss.fff` regardless of locale; `varbinary` as `0x…` hex.
- [ ] An `xml` value is shown as a link and opens in a new tab when clicked.
- [ ] Hovering a column header shows its data type.
- [ ] A 1,000,000-row result scrolls smoothly from first to last row.
- [ ] Cells cannot be edited.
- [ ] The grid's font follows the "Grid Results" font setting for editors opened after the change.

## 12. Dependencies
QE-006, RS-002, DLG-010.

## 13. Sources
- https://learn.microsoft.com/ssms/quickstarts/ssms-connect-query-sql-server (screenshots `query-results.png`, `results.png`)
- https://learn.microsoft.com/ssms/menu-help/options-environment-fonts-and-colors-page (Grid Results)
- https://learn.microsoft.com/ssms/scripting/xml-editor-sql-server-management-studio (XML opened from results)
- https://learn.microsoft.com/ssms/scripting/print-code-and-results
- https://learn.microsoft.com/ssms/release-notes-22 (data type tooltip, zoom, JSON viewing, NULL readability fix)
- Screenshots in `research/screenshots/`: `Grid Results and GitHub Copilot.png`, `Zoom results grid GIF.gif`, `results grid focus editor scroll.gif`, `sql-server-table-output-of-xml-data.png`.
