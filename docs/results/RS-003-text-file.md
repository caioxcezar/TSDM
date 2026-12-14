# RS-003 Results to text and results to file

## 1. ID & name
`RS-003` Results to Text / Results to File

## 2. Purpose
Renders result sets as formatted plain text, either in the results pane or streamed to a report
file chosen at execution time.

## 3. Phase / Priority
Phase 1. Results to Text: must. Results to File: should.

## 4. Layout

### Text view (Results tab in text mode)
Read-only monospace text view using the "Text Results" font; no line numbers; horizontal and
vertical scrollbars; no word wrap.

```
CustomerId  Name     Location       Email
----------- -------- -------------- ------------------------------
1           Orlando  Australia      NULL
2           Keith    India          keith0@adventure-works.com

(2 rows affected)

Total
-----------
4

(1 row affected)


Completion time: 2026-11-15T14:02:11.1234567-03:00
```

Captured layout (G-TEXT-RESULT): the pane has a single tab named `Results`; informational
messages that precede the first result set (for example `Changed language setting to
us_english.`) come directly before the header line with no blank line; each result set is
followed by a blank line, `(n rows affected)` and a blank line; **two** blank lines precede
`Completion time:`; the text ends with a line break.

### Save Results dialog (file mode)
Native file chooser titled **Save Results**, shown when execution starts, opened in the **Query
results directory** (documented). Fields (documented): **Save in** (folder), **File name**
(empty in version 22.12, G-FILE-DIALOG; TSDM proposes `SQLQuery<n>.rpt`), **Save as type**
(`Report files (*.rpt)` default, `All files (*)`), and `Encoding...` (the reference's `Save` split
button with a drop-down arrow).

On Linux, because Avalonia's native file chooser cannot host a split-button encoding control, the
TSDM **Save Results** dialog presents **Encoding** (UTF-8 with signature by default) and
**Line endings** (platform default) first, and **Choose File…** opens the native **Save Results**
file chooser with the proposed filename, filters and overwrite prompt. Cancelling either dialog
aborts execution without changing previous results or the status bar.

## 5. Controls

| Control | Type | Behavior |
| --- | --- | --- |
| Text view | read-only text | Selection with mouse/keyboard; Ctrl+C copies; Ctrl+A selects all; Ctrl+F finds †. |
| Save Results dialog | file chooser | Cancel aborts the execution before anything is sent. |

Formatting options (QE-008 ▸ Results ▸ Text): output format, include column headers, include the
query, scroll as results are received, right-align numerics, maximum characters per column
(default 256), display results in a separate tab.

## 6. Menus & context menus
Text view context menu: `Copy`, `Select All`, `---`, `Save Results As...`, `---`,
`Find...` †, `Print...`.

## 7. Behavior

### Column-aligned format (default) — G-TEXT-RESULT
1. Header line: column names, each padded to the column's width, separated by one space.
2. Underline line: `-` repeated to each column's width, separated by one space.
3. Data lines: values padded with spaces (left-aligned; numerics right-aligned only when the
   option is on).
4. A blank line, then the row count message, then a blank line. Messages are interleaved in
   arrival order (PRINT output, errors).
5. **Column width** is fixed before the first row prints, from metadata:
   `min(max(name length, type display width), max chars per column)` where type display width is
   e.g. int 11, bigint 20, smallint 6, tinyint 3, bit 5, money 21, datetime 23, date 10,
   uniqueidentifier 36, decimal(p,s) p+2, char/varchar(n) n, nvarchar(n) n, (max) types → the
   max-chars option. Captured: `int` 11, `nvarchar(100)` 100, `varchar(200)` 200, `money` 21,
   `date` 10, and `bit` 8 because the header `IsActive` is longer than the type width.
5a. The last column is not padded on data lines; its underline still spans the full width.
5b. Numbers are left-aligned and use the same text as the grid (money with the locale decimal
   separator: `1234,56` on pt-BR).
6. Values longer than the width are truncated without a marker.
7. NULL prints as `NULL`.
8. Line breaks inside values are replaced by spaces †.
9. With headers off, lines 1–2 are omitted.

### Delimited formats
Comma, tab, space or custom delimiter: values are written unpadded, separated by the delimiter;
header line has names separated the same way; the underline row is omitted †; no quoting.

### Streaming and scrolling
Text is appended as rows arrive. With "Scroll as results are received" on, the view follows the
end unless the user has scrolled up.

### Messages placement
Default: messages are in the same text stream and there is no separate Messages tab. With
"Display results in a separate tab" on, Results and Messages are separate tabs.

### Results to File (documented)
1. On Execute the Save Results dialog opens first. Cancel → execution does not start.
2. Result sets are written to the file in the text format above; the results pane shows the
   Messages tab with the usual messages plus a final line with the file path †. Cancelling the
   chooser leaves the previous results and the status bar unchanged (G-FILE-CANCELLED).
3. Each execution asks for a file again; choosing an existing file overwrites it after the
   chooser's confirmation.
4. Default encoding UTF-8 with signature †; `Encoding...` changes it.
5. Write errors abort the execution with an error box and cancel the query.

### Save Results As from the text view
Writes the entire text view to a file (`.rpt` default, or `.txt`).

### Size limits
The text view is virtualized; no hard cap. Above 100 MB of text a notice suggests Results to
File †.

## 8. Keyboard shortcuts
Ctrl+T Results to Text · Ctrl+Shift+F Results to File · Ctrl+C / Ctrl+A in the view.

## 9. SQL it runs
None.

## 10. Linux adaptation
Avalonia's native file chooser cannot host the reference's `Save` / `Encoding...` split button, so
TSDM shows a compact **Save Results** dialog for encoding and line endings before opening the
native **Save Results** file chooser. Line endings in `.rpt` files: platform default (LF on Linux)
unless the user picks another in that dialog †. The `.rpt` extension is kept for compatibility; the
file is plain text.

## 11. Acceptance criteria
- [ ] In text mode a SELECT prints a header line, a dashed underline, data lines, a blank line and `(n rows affected)`.
- [ ] An `int` column is 11 characters wide and a `varchar(8)` column 8 characters wide.
- [ ] A `varchar(max)` value longer than 256 characters is cut at 256 with the default option; raising the option to 1000 shows more.
- [ ] NULL prints as `NULL`.
- [ ] PRINT output appears in the same stream, in order with the result sets.
- [ ] Turning off "Include column headers" removes the header and underline lines.
- [ ] Choosing "Comma delimited" prints `a,b,c` style rows.
- [ ] Results to File asks for a file before running and writes the same text there; Cancel in the dialog runs nothing.
- [ ] The text view can be copied and saved from its context menu.
- [ ] The view follows new output while a long query streams, and stops following after the user scrolls up.

## 12. Dependencies
QE-003, QE-006, QE-008, RS-004.

## 13. Sources
- Reference captures (version 22.12): `docs/reference-captures/results-grid.md` G-TEXT-RESULT (exact text copied from the pane), G-FILE-DIALOG, G-FILE-CANCELLED; `options.md` Query Results ▸ SQL Server ▸ Results to Text.
- https://learn.microsoft.com/ssms/f1-help/database-engine-query-editor-sql-server-management-studio (Results to text, Results to file, .rpt, Save with Encoding)
- https://learn.microsoft.com/ssms/quickstarts/work-with-query-results (Save Results fields, Results to Text options)
- https://learn.microsoft.com/ssms/menu-help/options-environment-fonts-and-colors-page (Text Results)
- https://learn.microsoft.com/ssms/menu-help/options-query-execution (TEXTSIZE)
- https://learn.microsoft.com/sql/tools/sqlcmd/edit-sqlcmd-scripts-query-editor (example of text output with rows-affected lines)
