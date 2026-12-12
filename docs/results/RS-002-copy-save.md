# RS-002 Copy and save results

## 1. ID & name
`RS-002` Copy, Copy with Headers, Save Results As

## 2. Purpose
Getting data out of the results grid: clipboard copy with or without column headers and saving a
result set to a file.

## 3. Phase / Priority
Phase 1. Priority: must for Copy, Copy with Headers, and saving as CSV and TXT (the formats of
versions up to 22.3.3). Should for JSON, XML, Excel and Markdown (added in 22.4.1).

## 4. Layout
Commands on the grid context menu (RS-001 §6) and Edit menu. The reference puts export settings
inside its native chooser:

```
+-- Save Grid Results ------------------------------------------- [X] +
| Folder: <Query results directory>                                   |
| File name:    [Results.csv                                        ] |
| Save as type: [CSV (Comma delimited) (*.csv)                     ▾] |
| [ ] Include column headers      Encoding: [UTF-8               ▾]   |
|                                               [ Save ]  [ Cancel ]  |
+---------------------------------------------------------------------+
```

On Linux, the TSDM **Save Grid Results** dialog hosts the file type, header and encoding controls.
**Choose File…** opens the native save chooser with the corresponding filename and filter.

## 5. Controls

| Control | Type | Label | Default | Behavior |
| --- | --- | --- | --- | --- |
| Copy | command | `Copy` (Ctrl+C) | — | Copies selected cells, values only. |
| Copy with Headers | command | `Copy with Headers` (Ctrl+Shift+C) | — | Same, with a first line of column names for the selected columns. Documented shortcut. |
| Select All | command | `Select All` (Ctrl+A) | — | RS-001. |
| Save Results As... | command | `Save Results As...` | — | Opens the save dialog for the **focused grid's whole result set** (not just the selection). |
| Name | text | `Name:` | `Results.<ext>`, preselected (`Results.csv`, G-SAVEAS-DIALOG) | |
| Save as type | drop-down | `Save as type:` | last used type (version 22.8 behavior); first time CSV | Formats below (documented list). TSDM lists all formats in capture order and enables CSV, Text and All files in R-07. R-08 enables JSON, XML and Markdown. R-15 adds Excel. Default folder: the **Query results directory** option (DLG-010 ▸ Query Results ▸ SQL Server ▸ General; documented), when available. |
| Include column headers | check box | `Include column headers` | value of the option "Include column headers when saving the results grid" (default off, so unchecked) | Added to this dialog in version 22.10; sits under the type list. |
| Encoding | drop-down | `Encoding:` | `UTF-8` | Values in order: `UTF-8`, `Unicode`, `ANSI`, `Chinese Simplified (GB18030)` (G-SAVEAS-DIALOG). TSDM offers UTF-8, UTF-8 with signature, UTF-16 LE (`Unicode`) and the locale charset (`ANSI`). |

### File formats
| Type label | Ext | Phase 1 | Content rules |
| --- | --- | --- | --- |
| CSV (Comma delimited) | `.csv` | must | Separator = locale list separator † (comma when the locale's is not usable). Rows end with CR LF. Quoting: with option "Quote strings containing list separators when saving .csv results" on, a field containing the separator, `"` or a line break is wrapped in `"` with inner `"` doubled; with it off, written raw (reference default) †. TSDM defaults this option to **on** to produce valid CSV †. NULL is written as the text `NULL`. |
| Text (Tab delimited) | `.txt` | must | Tab-delimited, same as the clipboard format. |
| All files | `*` | must | Written as CSV. Last in the reference list: CSV, Text, JSON, XML, Excel, Markdown, All files. |
| Excel workbook | `.xlsx` | should | Added in 22.4.1 (documented). One sheet, header row bold, typed cells. |
| JSON | `.json` | should | Added in 22.4.1 (documented). Array of objects keyed by column name; NULL → `null`; duplicate column names get `_2`, `_3` suffixes (TSDM rule). |
| Markdown | `.md` | should | Added in 22.4.1 (documented). Pipe table; `|` escaped. |
| XML | `.xml` | should | Added in 22.4.1 (documented). `<rows><row><col name="…">value</col>…</row></rows>` (TSDM layout). |

TSDM export conventions pending OQ-019 †

- JSON and XML always use column names, so the header checkbox is disabled. JSON writes
  non-null grid values as strings and skips suffixes already present in the original names.
  XML preserves duplicate names and uses the text `NULL` for null cells.
- After applying the Retain CR/LF setting, XML encodes a column name or cell value containing
  characters forbidden by XML 1.0 with .NET's `XmlConvert.EncodeName`. The `<col>` element
  marks an encoded name with `nameEncoding="xml-name"` and an encoded value with
  `valueEncoding="xml-name"`. After parsing the XML, apply `XmlConvert.DecodeName` to each
  marked name attribute or cell value to recover the text.
- Markdown uses a blank header row when headers are unchecked and writes null cells as `NULL`.
  It backslash-escapes pipes, backslashes and inline Markdown delimiters in column names and
  values. It writes literal `&`, `<` and `>` as HTML entities. Retained CRLF, CR and LF use
  `<br>` so each data row stays on one line and literal `<br>` text remains distinguishable.
- Excel writes one worksheet with a bold header row when headers are checked. The encoding
  picker is disabled because the workbook format supplies its own encoding. SQL NULL becomes a
  blank cell. Numeric and bit columns use numeric and Boolean cells, respectively. Dates and
  timestamps from 1900 onward, as well as times, use formatted numeric cells when millisecond
  precision suffices. Values that need more than Excel's 15 significant digits to preserve an
  exact SQL number, dates before 1900, sub-millisecond times and timestamps, and timestamps with
  offsets are kept as text. SQL text is written literally, including leading zeroes and
  formula-like values.
- If the focused result set exceeds Excel's single-sheet limits of 1,048,576 rows (including a
  header) or 16,384 columns, or a cell exceeds 32,767 characters or 253 line feeds, the export
  reports an error and leaves the destination intact.
- XML and Markdown exports in ANSI replace characters the selected locale code page cannot
  encode with `?` to preserve the file structure.

## 6. Menus & context menus
Grid context menu items 1–4 (RS-001). Edit ▸ Copy mirrors Copy when a grid has focus.

## 7. Behavior

### Clipboard format
1. Plain text: cells of a row joined by TAB; rows joined by CR LF; no line break after the last row (G-Q1 clipboard capture).
2. Values use the same text as displayed (RS-001 rendering), but **untruncated by column width**
   (the retrieve limit still applies).
3. NULL is copied as the text `NULL`.
4. Line breaks inside values: with option "Retain CR/LF on copy or save" off (**default**,
   O: Results to Grid), each CR, LF and TAB inside a value is replaced by one space
   (`Line one  Line two with tab`); on, CR and LF are copied raw.
5. Non-contiguous selections: the bounding set of selected rows × selected columns is copied;
   cells in that rectangle that are not selected are copied as empty †.
6. Copy with Headers adds one header line with the selected columns' names (G-Q1: `Name→Email`
   then the rows). Version 22 has no option that makes plain Copy add headers: the related options
   are "Include column headers when dragging result sets" and "Include column headers when saving
   the results grid", both off by default.
7. Column order and row order follow the grid.
8. Besides `text/plain`, TSDM also offers `text/html` (a simple `<table>`) so pasting into a
   spreadsheet or mail keeps cells † (`could`).
9. Copying more than 500,000 cells shows a progress dialog with Cancel †; memory is bounded by
   streaming into the clipboard provider.

### Save
1. Writes all rows of the result set, streaming from the row store; a progress indicator appears
   in the application status bar. Esc cancels and deletes the staged file †.
2. Values are untruncated (up to the retrieve limit). The **Retain CR/LF on copy or save** setting
   controls replacement of CR, LF and TAB as for clipboard text above.
3. Existing file: the file chooser's overwrite confirmation.
4. Errors (permission, disk full): error box with the OS message.
5. If the query is still executing, Save is disabled until it finishes.
6. The last successfully used folder and type are remembered. A missing folder falls back to the
   configured Query results directory, then to the native chooser's default.

### Results to Text tab
Copy copies the selected text; Save Results As writes the text view to `.rpt`/`.txt` (RS-003).

## 8. Keyboard shortcuts
Ctrl+C Copy · Ctrl+Shift+C Copy with Headers · Ctrl+A Select All.

## 9. SQL it runs
None.

## 10. Linux adaptation
- Clipboard and file line endings stay CR LF for CSV (RFC 4180) and for clipboard interchange
  with spreadsheets; the tab-delimited `.txt` format uses the platform default (LF) †.
- Avalonia's native chooser accepts the path and handles overwrite confirmation. TSDM stages the
  export in the selected local folder and replaces the destination only after a complete write.
  Existing destinations must resolve to regular files. Special files such as named pipes produce
  a save error and are left intact. A Linux overwrite preserves ownership, mode and the existing
  POSIX access ACL. If those permissions cannot be preserved, TSDM reports a save error and keeps
  the original file intact.
- Clipboard content is offered lazily; because Wayland/X11 clipboards are owned by the running
  app, TSDM keeps copied data available until another copy happens and hands it to a clipboard
  manager on exit when one is present.

## 11. Acceptance criteria
- [ ] Selecting a 2×2 range and pressing Ctrl+C puts `a<TAB>b<CRLF>c<TAB>d` on the clipboard.
- [ ] Ctrl+Shift+C puts the column names on the first line.
- [ ] A value containing CR LF and TAB is copied with each of those characters replaced by one space while "Retain CR/LF on copy or save" is off (default).
- [ ] Save Results As proposes `Results.csv`, lists CSV, Text, JSON, XML, Excel, Markdown, All files in that order, and starts with Include column headers unchecked.
- [ ] NULL cells are copied as `NULL`.
- [ ] A value wider than its column is copied in full.
- [ ] Copying a whole column copies only that column's values, one per line.
- [ ] Save Results As writes every row of the focused result set as CSV, including rows never scrolled into view.
- [ ] With "Include column headers" checked the first CSV line holds the column names.
- [ ] A value containing a comma and a quote is written as a quoted field with the quote doubled when quoting is on.
- [ ] The dialog remembers the last used file type.
- [ ] With two grids, Save acts on the one that has focus.
- [ ] Saving to a read-only folder shows an error and creates no file.

## 12. Dependencies
RS-001, QE-006, QE-008, DLG-010.

## 13. Sources
- Reference captures (version 22.12): `docs/reference-captures/results-grid.md` G-Q1 clipboard (Copy, Copy with Headers), G-Q2 clipboard, G-SAVEAS-DIALOG; `options.md` Query Results ▸ SQL Server ▸ Results to Grid.
- https://learn.microsoft.com/ssms/sql-server-management-studio-keyboard-shortcuts (copy grid with headers)
- https://learn.microsoft.com/ssms/f1-help/database-engine-query-editor-sql-server-management-studio (Save Results, Save with Encoding)
- https://learn.microsoft.com/ssms/release-notes-22 (save formats, header check box, last used type)
- https://learn.microsoft.com/ssms/menu-help/advanced-save-options
- https://learn.microsoft.com/ssms/quickstarts/work-with-query-results (Save Grid Results, Save as type, formats by version, Query results directory)
- https://support.microsoft.com/en-us/excel/excel-specifications-and-limits (workbook limits)
