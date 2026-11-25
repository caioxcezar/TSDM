# Reference captures: results grid, text results, messages

Facts transcribed from the running reference app, version 22.12 (build 22.12.12405.243), English
(United States) UI, on 2026-11-16, against a local SQL Server 2025 (17.0) Developer instance.
Screenshots are local only (`research/captures/`, not committed). Sizes are approximate
physical pixels at 100% scaling.

Regional note: Windows regional format on the capture machine is pt-BR (decimal comma). Where a
value is formatted by the client with the regional format this is called out.

Test data: `TSDM_Capture.dbo.Customer` (3 rows, 12 columns of mixed types) and
`dbo.[Order]` (1,500 rows). Every batch started with `SET LANGUAGE us_english;` so that engine
messages are in English.

## Query 1: mixed types, NULLs, long text, XML, binary

```sql
SET LANGUAGE us_english;
SELECT CustomerId, Name, Email, Notes, Profile, Photo, Balance, Rate, CreatedAt, BirthDate, IsActive, RowGuid FROM dbo.Customer;
```

### G-Q1-RESULT-LEFT, G-Q1-RESULT-RIGHT — grid after execution
Screenshots: research/captures/G-Q1-RESULT-LEFT.png, G-Q1-RESULT-RIGHT.png (local only)

Layout after the first execution: the document splits horizontally; the editor keeps the top
part (about 45% of the height here), the results pane takes the rest. The results pane has a
tab strip at its top left with two tabs, each with a small icon: `Results` (grid icon,
selected) and `Messages` (page icon). The tab row is 18 px high.

```
[grid] Results  [page] Messages
+---+------------+------------+--------------------+---------------------------+-----
|   | CustomerId | Name       | Email              | Notes                     | Pro…
+---+------------+------------+--------------------+---------------------------+-----
| 1 | 1          | Ana Souza  | ana@example.test   | Long note text. Long n... | <pr…
| 2 | 2          | Bruno Lima | NULL (yellow)      | NULL (yellow)             | NUL…
| 3 | 3          | Carla Dias | carla@example.test | Line one  Line two wit…   | NUL…
+---+------------+------------+--------------------+---------------------------+-----
(empty light-gray area below the last row)
[<======== horizontal scroll bar ========>                                          ]
```

| Aspect | Observed |
|--------|----------|
| Row-number column | First column, gray header-style background, shows 1-based row numbers (`1`, `2`, `3`), ≈ 30 px wide; its header cell (top-left corner) is empty |
| Column headers | One row, plain text, left-aligned, gray background, not bold; header text is the column name exactly as returned |
| Row height | ≈ 19 px; header row ≈ 19 px |
| Font | Small sans-serif UI font (looks like the classic 8–9 pt dialog font), same for header and cells |
| Grid lines | Thin light-gray lines between all rows and columns |
| Alignment | All cell text left-aligned, including numbers |
| Initial column widths | Fitted to the wider of header and data, with a cap: `CustomerId` ≈ 74, `Name` ≈ 66, `Email` ≈ 110, `Notes` ≈ 250 (capped; text cut with `...`), `Profile` ≈ 262 (capped), `Photo` ≈ 228, `Balance` ≈ 72, `Rate` ≈ 55, `CreatedAt` ≈ 160, `BirthDate` ≈ 70, `IsActive` ≈ 55, `RowGuid` ≈ 235 |
| NULL | The literal text `NULL` in normal text color on a **pale yellow** cell background |
| Long text (`nvarchar(max)`, 960 chars) | Single line, cut at the column width; a trailing `...` is drawn when the text does not fit |
| Text with CR LF and TAB | Shown on one line; each control character is drawn as a space (`Line one  Line two with tab`) |
| XML | Blue underlined hyperlink text showing the start of the XML (`<profile><tier>gold</tier><tags><tag>a</tag><tag…`); cut at the column cap |
| Binary (`varbinary`) | `0x` + upper-case hex, in full: `0x89504E470D0A1A0A0000000D49484452`, `0x00FF` |
| `money` | Formatted with the **Windows regional decimal separator** and at least two decimals: `1234,56`, `0,00`, `99999,9999` (server values 1234.5600, 0.0000, 99999.9999) |
| `decimal(9,4)` | Invariant format with full scale: `0.1250`, `12.5000` |
| `datetime2(7)` | `2026-11-16 13:50:23.9188845` (`yyyy-MM-dd HH:mm:ss.fffffff`) |
| `date` | `1990-02-28` |
| `bit` | `1` / `0` |
| `uniqueidentifier` | Upper-case with hyphens: `C0C9B04B-C0D6-4E12-AF33-22C13D38904A` |
| `int` | Plain digits, no grouping |

### Selection (G-SEL-ROW, G-SEL-COL and inline observations)
Screenshots: research/captures/G-SEL-ROW.png, G-SEL-COL.png (local only)

| Action | Result |
|--------|--------|
| After execution | Cell (row 1, column 1) is the current cell: it has a dotted focus rectangle and is not filled |
| Click a cell | That cell gets a light-blue fill and a dotted focus rectangle; the status bar shows its position (`Row: 2, Col: 3`) |
| Click, then Shift+click another cell | The rectangular range between them is filled light blue; the anchor cell keeps the dotted rectangle |
| Click a row-number cell | The whole row is filled light blue; the row-number cell itself is not highlighted |
| Click a column header | The whole column is filled light blue (no sorting happens); the header cell itself is not highlighted |
| Click the top-left corner cell | All cells are selected |
| Ctrl+A | All cells are selected |
| Selected NULL cells | The pale yellow background is replaced by the selection fill; text color does not change |

Selection fill is a light blue (not the dark system highlight); text stays black.

### G-Q1-CELL-CTX, G-ROWHDR-CTX, G-COLHDR-CTX, G-CORNER-CTX — grid context menu
Screenshots: research/captures/G-Q1-CELL-CTX.png, G-ROWHDR-CTX.png, G-COLHDR-CTX.png, G-CORNER-CTX.png (local only)
The same menu opens on a cell, a row-number cell, a column header and the corner.
| # | Label (exact) | Shortcut | State | Notes |
|---|---------------|----------|-------|-------|
| 1 | Cop&y | Ctrl+C | enabled | icon |
| 2 | Copy with Headers | Ctrl+Shift+C | enabled | |
| 3 | Select &All | Ctrl+A | enabled | icon |
| — | separator | | | |
| 4 | Sa&ve Results As... | | enabled | |
| — | separator | | | |
| 5 | Page Set&up... | | enabled | icon |
| 6 | &Print... | | enabled | icon |

(Access keys were underlined when the menu was opened a second time in the same grid.)

### Clipboard: Copy (Ctrl+C) with all cells selected
Exact clipboard text (`→` = TAB, `↵` = CR LF; the 960-character note is abbreviated here as `<960 chars>`):

```
1→Ana Souza→ana@example.test→<960 chars: "Long note text. " × 60, with the trailing space>→<profile><tier>gold</tier><tags><tag>a</tag><tag>b</tag></tags></profile>→0x89504E470D0A1A0A0000000D49484452→1234,56→0.1250→2026-11-16 13:50:23.9188845→1990-02-28→1→C0C9B04B-C0D6-4E12-AF33-22C13D38904A↵
2→Bruno Lima→NULL→NULL→NULL→NULL→0,00→NULL→2026-11-16 13:50:23.9188845→NULL→1→8F70811F-0BFE-4C02-91C0-B3F0449D43E7↵
3→Carla Dias→carla@example.test→Line one  Line two with tab→NULL→0x00FF→99999,9999→12.5000→2026-11-16 13:50:23.9188845→2001-12-31→1→5C3C8E38-894C-4215-A095-ECE054949787
```

- Columns separated by TAB, rows by CR LF, **no** line break after the last row.
- No header row, no row numbers.
- NULL is copied as the text `NULL`.
- Long text and XML are copied in full (not cut at the display width).
- CR, LF and TAB inside a value are each replaced by one space (`Line one` + CR LF +
  `Line two` + TAB + `with tab` became `Line one  Line two with tab`).
- Values use the same text as the grid (money with the regional decimal comma).

### Clipboard: Copy with Headers (Ctrl+Shift+C) with a 2×2 range selected (rows 2–3, Name–Email)

```
Name→Email↵
Bruno Lima→NULL↵
Carla Dias→carla@example.test
```

Header row first (only the selected columns), then the data rows; same separators.

### G-Q1-MESSAGES — Messages tab
Screenshot: research/captures/G-Q1-MESSAGES.png (local only)
Monospaced font (Courier-like), black text on white, read-only with a text caret after the last
line. Exact content:

```
Changed language setting to us_english.

(3 rows affected)

Completion time: 2026-11-16T14:23:34.2086393-03:00
```

- The informational message of `SET LANGUAGE` comes first, followed by a blank line.
- Row count line: `(3 rows affected)`, followed by a blank line.
- Last line: `Completion time: ` + local time as `yyyy-MM-ddTHH:mm:ss.fffffffzzz` (7 fractional
  digits, UTC offset with a colon).

### Status after execution
- Tab title gains a `*` once the text is modified: `SQLQuery1.s...MUser (56))*`.
- Editor status bar (yellow): a green check icon and `Query executed successfully.` at the
  left; at the right `… | TSDM_Capture | 00:00:00 | Row: 1, Col: 1 | 3 rows`. The
  `Row: r, Col: c` cell follows the current grid cell (1-based).
- Main window status bar: `Ready`.

## Query 2: more types, empty result set, several result sets

```sql
SET LANGUAGE us_english;
SELECT CAST(NULL AS int) AS n, CAST('2026-11-16T14:22:33.123' AS datetime) AS dt, CAST('2026-11-16T14:22:00' AS smalldatetime) AS sdt, CAST('2026-11-16T14:22:33.1234567+02:00' AS datetimeoffset) AS dto, CAST('14:22:33.1234567' AS time) AS t, CAST(1234567.891 AS float) AS f, CAST(1.5 AS real) AS r, CAST(123456789012 AS bigint) AS bi, CAST(255 AS tinyint) AS ti, CAST(-1234.5 AS smallmoney) AS sm, CAST(1 AS bit) AS b, CAST(N'' AS nvarchar(10)) AS empty_str, CAST('abc' AS char(6)) AS padded, CAST(42 AS sql_variant) AS sv, CAST(0x AS varbinary(10)) AS empty_bin, 1 + 1, CAST('<a b="1"/>' AS xml);
SELECT TOP (0) * FROM dbo.[Order];
SELECT OrderId, Total FROM dbo.[Order] WHERE OrderId <= 2;
```

### G-Q2-RESULT, G-Q2-SELECTALL — three result sets
Screenshots: research/captures/G-Q2-RESULT.png, G-Q2-SELECTALL.png (local only)

- One `Results` tab holds **all** result sets, stacked vertically as separate grids, each with
  its own header row, row numbers starting at 1 and its own horizontal scroll bar when needed.
  With three sets the pane was divided into three bands of roughly equal height (≈ 120 px
  each), separated by thin splitter lines; unused space inside a band is light gray.
- An empty result set shows only its header row (`OrderId | CustomerId | OrderDate | Total |
  Status`), no rows and no placeholder text.
- A column without a name has the header `(No column name)`.
- Status bar row count is the total over all sets (`3 rows`).
- Ctrl+A selects all cells of the grid that has focus only (the other grids are unaffected).
- The current cell of a grid that has not been clicked is drawn with a dotted rectangle and a
  white background, even when it holds NULL; the pale yellow NULL background appears once the
  current cell moves elsewhere.

Exact text per type (clipboard, Copy with Headers, first grid):

```
n→dt→sdt→dto→t→f→r→bi→ti→sm→b→empty_str→padded→sv→empty_bin→(No column name)→(No column name)↵
NULL→2026-11-16 14:22:33.123→2026-11-16 14:22:00→2026-11-16 14:22:33.1234567 +02:00→14:22:33.1234567→1234567,891→1,5→123456789012→255→-1234,50→1→→abc   →42→0x→2→<a b="1" />
```

| Type | Server value | Grid / clipboard text | Notes |
|------|--------------|-----------------------|-------|
| `datetime` | 2026-11-16 14:22:33.123 | `2026-11-16 14:22:33.123` | 3 fractional digits always (`10:30:00.000`) |
| `smalldatetime` | 2026-11-16 14:22 | `2026-11-16 14:22:00` | |
| `datetimeoffset(7)` | …+02:00 | `2026-11-16 14:22:33.1234567 +02:00` | space before the offset |
| `time(7)` | | `14:22:33.1234567` | |
| `float` | 1234567.891 | `1234567,891` | regional decimal separator, no grouping |
| `real` | 1.5 | `1,5` | regional decimal separator |
| `bigint`, `tinyint` | | `123456789012`, `255` | |
| `smallmoney` | -1234.5 | `-1234,50` | regional separator, at least 2 decimals |
| `nvarchar` empty string | '' | empty cell (white, no text) | distinguishable from NULL |
| `char(6)` | 'abc' | `abc   ` | trailing pad spaces kept |
| `sql_variant` | 42 | `42` | |
| `varbinary` empty | 0x | `0x` | |
| `xml` | `<a b="1"/>` | `<a b="1" />` | as serialized by the engine; hyperlink in the grid |

### G-Q2-MESSAGES
Screenshot: research/captures/G-Q2-MESSAGES.png (local only)

```
Changed language setting to us_english.

(1 row affected)

(0 rows affected)

(2 rows affected)

Completion time: 2026-11-16T14:25:41.0359609-03:00
```

Singular `(1 row affected)`, plural otherwise including `(0 rows affected)`; one blank line
after each count line.

## Query 3: 1,500 rows, status while executing

```sql
SET LANGUAGE us_english;
WAITFOR DELAY '00:00:06';
SELECT OrderId, CustomerId, OrderDate, Total, Status FROM dbo.[Order] ORDER BY OrderId;
```

### G-Q3-EXECUTING — while the batch runs
Screenshot: research/captures/G-Q3-EXECUTING.png (local only)
- Tab title: `SQLQuery1.s...Executing...*` (the connection part is replaced by `Executing...`).
- Editor status bar, left: `Executing query...` (animated icon); the elapsed-time cell counts
  up (`00:00:02`); row cell shows `0 rows`.
- SQL Editor toolbar: `Execute` disabled, the stop square is **red** and enabled; database
  combo, Parse, plan and results-destination buttons are disabled. Comment/indent buttons stay
  enabled.
- The results pane is already shown with `Results` and `Messages` tabs; `Messages` is selected
  and empty until data arrives.
- Main window status bar stays `Ready`.

### G-Q3-RESULT — after completion
Screenshot: research/captures/G-Q3-RESULT.png (local only)
- Status bar: `Query executed successfully.` | … | `00:00:06` | `Row: 1, Col: 1` | `1.500 rows`.
  The row count uses the **regional thousands separator** (pt-BR: `1.500`).
- The `Results` tab is selected automatically; rows 1–19 visible, vertical scroll bar at the
  right; row-number column widens with the number of digits.
- All 1,500 rows are in the grid (no paging or "load more").
- Messages (G-Q3-MESSAGES): `Changed language setting to us_english.`, blank,
  `(1500 rows affected)` (no separator in the message), blank, `Completion time: …`.

## Queries 4 and 5: errors and informational messages

### G-Q4-ERRORS
Screenshot: research/captures/G-Q4-ERRORS.png (local only)

```sql
SET LANGUAGE us_english;
PRINT 'hello from print';
SELECT 1/0 AS x;
SELECT * FROM dbo.NoSuchTable;
RAISERROR('custom %s', 16, 1, 'error');
RAISERROR('info only', 10, 1);
GO
SELEC 1;
GO
SELECT 1 AS ok;
```

Messages tab (lines marked ▌ are **red**, the others black):

```
  Changed language setting to us_english.
  hello from print
▌ Msg 8134, Level 16, State 1, Line 3
▌ Divide by zero error encountered.
▌ Msg 208, Level 16, State 1, Line 4
▌ Invalid object name 'dbo.NoSuchTable'.
▌ Msg 2812, Level 16, State 62, Line 8
▌ Could not find stored procedure 'SELEC'.

  (1 row affected)

  Completion time: 2026-11-16T14:26:31.3043396-03:00
```

- Error format: two lines, `Msg <number>, Level <severity>, State <state>, Line <line>` then the
  message text; both red. `Line` is the line number in the editor (not relative to the batch).
- No blank line between consecutive messages; a blank line precedes a row-count line.
- With errors and a result set, the pane shows `Results` and `Messages` and selects `Messages`.
- Status bar: yellow warning-triangle icon and `Query completed with errors.`; `1 rows`.
- Editor: red squiggles under `dbo.NoSuchTable` and `SELEC`; the bottom margin shows a red
  circle-x with `2`, a yellow triangle with `0`, and up/down arrows instead of
  `No issues found`.

### G-Q5-SYNTAX
Screenshot: research/captures/G-Q5-SYNTAX.png (local only)

```sql
SET LANGUAGE us_english;
GO
SELECT FROM;
GO
RAISERROR('custom %s', 16, 1, 'error');
RAISERROR('info only', 10, 1);
PRINT 'after';
GO
```

```
  Changed language setting to us_english.
▌ Msg 156, Level 15, State 1, Line 3
▌ Incorrect syntax near the keyword 'FROM'.
▌ Msg 50000, Level 16, State 1, Line 5
▌ custom error
  info only
  after

  Completion time: 2026-11-16T14:26:48.7193414-03:00
```

- Severity 10 `RAISERROR` and `PRINT` output are plain black lines without a `Msg` header.
- When no statement returns a result set, the pane has only the `Messages` tab.

### G-MSG-CTX — Messages pane context menu
Screenshot: research/captures/G-MSG-CTX.png (local only)
| # | Label (exact) | Shortcut | Notes |
|---|---------------|----------|-------|
| 1 | Cut | Ctrl+X | icon |
| 2 | Copy | Ctrl+C | icon |
| 3 | Paste | Ctrl+V | icon |
| 4 | Show Clipboard History | Ctrl+Shift+V | icon |
| 5 | Duplicate | Ctrl+D | icon |
| 6 | Delete | Del | icon |
| — | separator | | |
| 7 | Save Results As... | | |
| — | separator | | |
| 8 | Page Setup... | | icon |
| 9 | Print... | | icon |

The pane is read-only; the editing rows are listed all the same. The pane has its own bottom
margin: zoom `100 %`, `No issues found`, `Ln: 13, Ch: 1`, `TABS`, `MIXED`, `UTF-8 with BOM`.

## Query 6: cancel

```sql
SET LANGUAGE us_english;
SELECT 1 AS before_wait;
WAITFOR DELAY '00:00:40';
SELECT 2 AS after_wait;
```

### G-Q6-CANCELLING, G-Q6-CANCELLED
Screenshots: research/captures/G-Q6-CANCELLING.png, G-Q6-CANCELLED.png (local only)
Cancelled with the toolbar stop button after 4 s (Alt+Break is the documented shortcut; the
key could not be sent by the capture tool).
- G-Q6-CANCELLING shows a spinner and `Canceling query...` while cancellation is in progress.
- G-Q6-CANCELLED shows the red circle-x icon and `Query canceled.` after cancellation finishes.
  Both captures show `00:00:04` elapsed and `0 rows`.
- Messages:
  ```
  Changed language setting to us_english.
  Query was canceled by user.
  ```
  Both lines black. No `Completion time` line and no row-count line.
- Only the `Messages` tab is shown: the result set of the first SELECT, produced before the
  wait, is **not** displayed.

### G-Q6-CANCELLED-AFTER-RESULT

In a live reference check for PR #360, `SELECT 1 AS BeforeCancel;` ran in its own batch
before `WAITFOR DELAY '00:01:00';`. The query was canceled during the wait with the first
grid already visible. Results remained available with `BeforeCancel = 1`. Messages showed
the one-row count followed by `Query was canceled by user.` and no completion timestamp.

### G-UPDATE-COUNT-WITHOUT-COMPLETION

In a live reference check for PR #360, **Show completion time** was disabled. A standalone
UPDATE of three rows in a temporary table produced only `(3 rows affected)`, with a blank
line above and below it.

## Results to Text

```sql
SET LANGUAGE us_english;
SELECT CustomerId, Name, Email, Balance, BirthDate, IsActive FROM dbo.Customer;
SELECT OrderId, Total FROM dbo.[Order] WHERE OrderId <= 2;
```

### G-TEXT-RESULT
Screenshot: research/captures/G-TEXT-RESULT.png (local only)
Selected with Ctrl+T (toolbar button framed). The pane has a **single** tab named `Results`
(page icon); result sets and messages are interleaved in one monospaced text view with a
horizontal scroll bar. Exact text (Ctrl+A, Ctrl+C in the pane; `·` marks nothing, spaces are
literal; long runs are abbreviated as `<n spaces>` / `<n dashes>`):

```
Changed language setting to us_english.
CustomerId  Name<96 spaces> Email<195 spaces> Balance               BirthDate  IsActive
----------- <100 dashes> <200 dashes> --------------------- ---------- --------
1           Ana Souza<91 spaces> ana@example.test<184 spaces> 1234,56               1990-02-28 1
2           Bruno Lima<90 spaces> NULL<196 spaces> 0,00                  NULL       1
3           Carla Dias<90 spaces> carla@example.test<182 spaces> 99999,9999            2001-12-31 1

(3 rows affected)

OrderId     Total
----------- ---------------------
1           1,50
2           3,00

(2 rows affected)


Completion time: 2026-11-16T14:27:22.0419328-03:00
```

- Column width = max(header length, type display width): `int` 11, `nvarchar(100)` 100,
  `varchar(200)` 200, `money` 21, `date` 10, `bit` 8 here (header `IsActive`).
- Columns are separated by one space; the dash line repeats `-` for the full column width.
- Every value is left-aligned and padded with spaces (numbers too); the last column is not
  padded.
- NULL is the text `NULL`.
- After each set: blank line, `(n rows affected)`, blank line. Two blank lines precede
  `Completion time:`. The text ends with CR LF.
- The first message (`Changed language…`) is directly followed by the header line, without a
  blank line.
- Status bar: `Query executed successfully.` … `5 rows`.
- Pane bottom margin while text is selected: `Ln: 19, Ch: 1`, `(1995 chars, 18 lines)`, `TABS`,
  `MIXED`, `UTF-8 with BOM`.

## Results to File

### G-FILE-DIALOG, G-FILE-CANCELLED
Screenshots: research/captures/G-FILE-DIALOG.png, G-FILE-CANCELLED.png (local only)
Selected with Ctrl+Shift+F. Pressing F5 opens the operating system's Save dialog **before**
the query runs:
- Title: `Save Results`
- File name: empty. File type: `Report files (*.rpt)`.
- Buttons: `Save` with a drop-down arrow (split button), and the OS Cancel button.
- Starts in the user's Documents folder.

Cancelling the dialog: the query does not run; the previous results stay in the pane; the
status bar is unchanged. The destination stays "Results to File" until switched back
(switched back to Results to Grid through Query ▸ Results To).

## Save Results As… (from the grid context menu)

### G-SAVEAS-DIALOG
Screenshot: research/captures/G-SAVEAS-DIALOG.png (local only); the two drop-downs were read on
screen only (keyboard capture is blocked inside file dialogs).
OS Save dialog with extra controls under the file-type row:
- Title: `Save Grid Results`
- File name: `Results.csv` (preselected). 
- File type list, in order: `CSV (Comma delimited) (*.csv)` (default),
  `Text (Tab delimited) (*.txt)`, `JSON (*.json)`, `XML (*.xml)`, `Excel (*.xlsx)`,
  `Markdown (*.md)`, `All files (*.*)`.
- Check box `Include column headers`: unchecked by default.
- `Encoding:` drop-down: `UTF-8` (default), `Unicode`, `ANSI`, `Chinese Simplified (GB18030)`.
- OS Save and Cancel buttons. Cancelled; nothing was written, so file contents (quoting,
  JSON/XML/Markdown layout) were **not** observed.
