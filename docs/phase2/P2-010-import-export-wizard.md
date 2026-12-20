# P2-010 Import and Export Data wizard (flat files)

## 1. ID & name
`P2-010` Import and Export Data wizard, limited to flat-file sources and destinations

## 2. Purpose
Copies data between a database on the connected engine and a delimited or fixed-width text file,
in either direction, with column mapping and type-conversion review. It follows the reference's
"Import and Export Wizard" page by page, restricted to the two providers that matter for TSDM.

## 3. Phase / Priority
Phase 2. Priority: should for export to a flat file; could for import from a flat file (P2-009
already covers simple imports) and for engine-to-engine copies.

## 4. Layout
Wizard frame (DLG-002 §4.2). Title `Import and Export Wizard`. Pages, in the documented order
(not every page appears in every run):

| # | Page | Shown when |
| --- | --- | --- |
| 1 | Welcome to the Import and Export Wizard | unless "Do not show this starting page again" was checked |
| 2 | Choose a Data Source | always |
| 3 | Choose a Destination | always |
| 4 | Specify Table Copy or Query | source is a database |
| 5a | Select Source Tables and Views | copy tables, destination is a database |
| 5b | Provide a Source Query | write a query |
| 6 | Configure Flat File Destination | destination is a flat file |
| 7 | Review Data Type Mapping | a mapping may not succeed |
| 8 | Save and Run Package → Run immediately only | always (TSDM shows only the Run choice, see §7) |
| 9 | Complete the Wizard | always |
| 10 | Performing Operation | after Finish |

### Choose a Data Source / Choose a Destination
```
| Data source: [Flat File Source                                  ▾]                        |
| (provider-specific options below)                                                         |
```
Providers offered by TSDM: `Flat File Source` / `Flat File Destination`, and `SQL Server` (the
engine through TSDM's driver). The reference lists every installed provider; others are out of
scope.

**SQL Server provider options** (documented for the reference's managed provider): Server name
(`Data Source`; `host,port` allowed), Authentication (TSDM methods from DLG-001), User ID /
Password when SQL Server Authentication, Database (`Initial Catalog`; drop-down filled after valid
login info). Defaults to the server and database the wizard was started from.

**Flat file source** — four tabs (documented): **General**, **Columns**, **Advanced**, **Preview**.
```
General
| File name: [~/data/customers.csv                    ] [ Browse... ]                        |
| Locale: [English (United States) ▾]   [x] Unicode   Code page: [65001 (UTF-8) ▾]           |
| Format: [Delimited ▾]                 Text qualifier: [<none>      ]                       |
| Header row delimiter: [{CR}{LF} ▾]    Header rows to skip: [0 ⇅]                           |
| [x] Column names in the first data row                                                     |
Columns (Delimited)
| Row delimiter: [{CR}{LF} ▾]   Column delimiter: [Comma {,} ▾]                              |
| Preview rows: (grid)                                     [ Refresh ] [ Reset Columns ]     |
Advanced
| Columns list | Properties grid: Name, ColumnDelimiter, ColumnType, InputColumnWidth,        |
|              | DataPrecision, DataScale, DataType, OutputColumnWidth, TextQualified          |
| [ New ▾ ] [ Delete ] [ Suggest Types... ]                                                  |
Preview
| Data rows to skip: [0 ⇅]   (grid)                                        [ Refresh ]        |
```
TSDM details †: when a source file is chosen, Header row delimiter and Row delimiter default to the
file's first line ending (`{CR}{LF}`, `{LF}` or `{CR}`). Fixed-width and ragged-right column widths
are counted in characters and edited through `InputColumnWidth` on Advanced (no visual ruler).

**Flat file destination** (documented): File name + Browse, Locale, Unicode, Code page, Format
(Delimited, Fixed width, Ragged right), Text qualifier, Column names in the first data row.
TSDM defaults †: Locale = the current culture (English (United States) when it is invariant),
Unicode off, Code page `65001 (UTF-8)` from the list 65001, 1252, 28591, 20127 (disabled while
Unicode is checked), Format Delimited, Text qualifier empty, Column names in the first data row
checked.

Both pages default to the provider on the side the wizard was started from: Import Data... opens
with Flat File Source → SQL Server, Export Data... with SQL Server → Flat File Destination. A flat
file cannot be copied to another flat file; Choose a Destination explains this and blocks Next.
For the preselected server with the originating session's credentials and an empty password, the
Database list is read through that session; any other server or login needs **Refresh** (or
opening the drop-down) to read the list with the entered login information.

### Specify Table Copy or Query
`(•) Copy data from one or more tables or views` / `( ) Write a query to specify the data to
transfer` (documented). A query copies to exactly one destination.

Copy data is selected when the page opens. Pages that do not apply to the current choices are left
out of the step list and skipped by Next and Back; they appear as soon as a choice needs them.

### Provide a Source Query
`SQL statement` multi-line box, `Parse` (30-second limit; documented), `Browse...` (load a `.sql`
file). TSDM shows the Parse result in a status line under the box †: `This SQL statement is
valid.`, the engine's error (for example a syntax error), or a notice that the statement returns no
result set. Next parses the statement first and stays on the page when it is not valid.

### Select Source Tables and Views
Grid `[x] Source | Destination` (documented): each checked source row maps to an existing
destination table chosen from a drop-down or to a new table name typed in. With a query the only
source row is `[Query]`. Buttons `Edit Mappings...`, `Preview...` (up to 200 rows; documented).
TSDM details †: table rows start unchecked; the `[Query]` row (and a flat-file source's single row)
is checked and cannot be cleared. A destination defaults to the table of the same name in the
destination database (compared without case; views are not offered as destinations), otherwise
to that name as a new table; `[Query]` defaults to `[dbo].[Query]` and a flat file to
`[dbo].[<file name without extension>]`. A destination must be a two-part `[schema].[table]` name.
Preview shows the current row's first 200 rows in a read-only grid.

### Configure Flat File Destination
`Source table or view` (drop-down, or `[Query]`), `Row delimiter`, `Column delimiter` (fixed lists
`{CR}{LF}`, `{CR}`, `{LF}`, `Semicolon {;}`, `Colon {:}`, `Comma {,}`, `Tab {t}`, `Vertical bar
{|}`; no custom values; documented), `Edit Mappings...`, `Preview...`.
TSDM details †: Row delimiter defaults to `{LF}` (§10) and Column delimiter to `Comma {,}`.
`Edit Mappings...` opens Column Mappings with table-creation options disabled so output columns can
be renamed or ignored; `Preview...` shows up to 200 rows of the selected source.

### Column Mappings dialog
```
| Source: Sales.Customer            Destination: [dbo].[CustomerNew]                       |
| (•) Create destination table   [ Edit SQL... ]                                           |
| ( ) Delete rows in destination table   ( ) Append rows to the destination table          |
| [ ] Drop and re-create destination table    [ ] Enable identity insert                   |
| Mappings:                                                                                 |
| Source       | Destination   | Type        | Nullable | Size | Precision | Scale          |
| CustomerID   | CustomerID    | int         | [ ]      |      |           |                |
| AccountNumber| <ignore>    ▾ |             |          |      |           |                |
|                                                              [ OK ] [ Cancel ] [ Help ]  |
```
All option names documented. `Edit SQL...` opens **Create Table SQL Statement** (editable
generated `CREATE TABLE`, `Auto Generate` restores it; documented). Create/Edit SQL are enabled only
for a new destination; Drop and re-create only when the wizard created the table.

TSDM details †: `Edit Mappings...` on Select Source Tables and Views opens the dialog for the
current row once it is checked and names a `[schema].[table]` destination. A new table selects
Create destination table, with Delete rows and Append disabled. Every column uses its source name,
type and nullability (`rowversion` becomes `binary(8)`). The Destination cell is editable, and Type,
Nullable, Size, Precision and Scale can be edited. An existing table selects Append rows, with
Create and Edit SQL disabled. Its writable columns (not computed, not `rowversion`) map by name
without case, and other source columns get `<ignore>`. Type and the following cells show the
destination column read-only. Drop and re-create stays disabled because the reference only applies
it when a saved package runs again, and TSDM saves no packages. Enable identity insert starts
cleared. OK requires at least one mapped column, unique destination names of 1–128 characters, and
valid types. Ignored columns are left out of the `CREATE TABLE` and of the copied values. An edited
statement is kept when mappings change, until Auto Generate. The accepted mappings stay with the
row until its destination changes. A flat-file source lists its detected columns as `varchar(50)`
(§7 rule 3).

### Review Data Type Mapping
Upper **Table** list (conversion icon, Source, destination icon, Destination); middle **Data type
mapping** list (conversion icon, Source Column, Source Type, Destination Column, Destination
Type, Convert check box, On Error, On Truncation); bottom **On Error (global)** and **On
Truncation (global)**, each `Fail` (default) or `Ignore` (all documented). Icons: green check =
expected to succeed, yellow warning = may fail, red error = will fail (documented meaning).
Double-click a row opens **Column Conversion Details**.

### Complete the Wizard / Performing Operation
Summary text (source, destination, data, run immediately). Progress grid `Action | Status |
Message` (documented), `Stop`, `Report ▾` (View Report, Save Report to File, Copy Report to
Clipboard; documented "send by e-mail" is omitted), `Close`.

## 5. Controls
As drawn in section 4. All labels above are documented except where marked.

## 6. Menus & context menus
Entry points (documented): database ▸ Tasks ▸ **Import Data...** (opens with destination =
that database) and **Export Data...** (opens with source = that database).

## 7. Behavior
1. F1 on any page opens help for that page (documented).
2. **Next** validates the page. Choose a Data Source requires an existing readable file or a
   successful connection.
3. **Flat-file reading.** Delimiter/format options are applied live to the Preview grids. Suggest
   Types samples rows (default 200 †) and proposes types and widths. Columns default to string
   type `DT_STR(50)`-equivalent `varchar(50)` until changed (the documentation notes numbers start
   as strings).
4. **Mapping.** Columns map by name by default; unmapped destination columns get `<ignore>`.
   A new destination table uses the source column names and the mapped types.
5. **Run.** The reference builds a package that it can also save (to a server or to a `.dtsx`
   file) on the Save and Run Package page. TSDM has no package runtime: the page offers only
   `[x] Run immediately` (checked, disabled) and explains that saving is not available. The copy
   is executed by TSDM's own engine: streaming reader → converter → bulk-copy writer (engine
   destination) or file writer (file destination), in one transaction for engine destinations.
6. **Errors.** With On Error = Fail the run stops at the first conversion error, rolls back an
   engine destination, deletes a partly written file, and the failing action shows Error with the
   row number. With Ignore, failing rows are skipped and counted in the Message column.
7. **Stop** interrupts the run with the same cleanup.
8. Finished runs show `Success` per action and the number of rows transferred.

## 8. Keyboard shortcuts
Wizard keys (DLG-002). F1 = help for the current page.

## 9. SQL it runs
- Table lists: `sys.tables`, `sys.views` with schemas.
- Query parse: `SET FMTONLY`-free metadata via `sys.sp_describe_first_result_set @tsql`.
- New table: the (possibly edited) `CREATE TABLE` from Create Table SQL Statement.
- Delete rows option: `DELETE FROM [s].[t]`; Drop and re-create: `DROP TABLE` then `CREATE TABLE`.
- Identity insert: `SET IDENTITY_INSERT [s].[t] ON` around the load (bulk copy with keep-identity).
- Export: `SELECT * FROM [s].[t]` or the user's query, streamed.

## 10. Linux adaptation
The reference wizard is a separate 32/64-bit Windows program bound to installed data providers;
TSDM implements the flat-file and engine paths natively. Files are read and written on the
client. Default row delimiter for new destination files is `{LF}`; `{CR}{LF}` remains available.
In Create Table SQL Statement, Enter adds a line as in other TSDM text boxes, and OK is clicked. The
reference closes the dialog on Enter and uses Ctrl+Enter for a new line.

## 11. Acceptance criteria
- [ ] Tasks ▸ Export Data... on a database opens the wizard with that database as source.
- [ ] Choosing Flat File Destination and Copy data from one or more tables leads to Configure Flat File Destination with the documented delimiter lists and no custom delimiter.
- [ ] Exporting a table writes a file with a header row and one line per row using the chosen delimiters.
- [ ] Writing a query instead exports exactly the query result; Parse reports syntax errors.
- [ ] Tasks ▸ Import Data... from a CSV into a new table creates the table with the mapped types and loads all rows.
- [ ] Column Mappings can ignore a column; the column is not copied.
- [ ] A mapping from a string column to int shows a warning on Review Data Type Mapping; with On Error = Fail an invalid value stops the run and leaves no rows in the destination.
- [ ] Performing Operation shows Action, Status and Message per step and Stop interrupts the run.
- [ ] Save and Run Package shows Run immediately only.

## 12. Dependencies
DLG-002, DLG-001, OE-004, P2-009, RS-002.

## 13. Sources
- https://learn.microsoft.com/sql/integration-services/import-export-data/steps-in-the-sql-server-import-and-export-wizard
- https://learn.microsoft.com/sql/integration-services/import-export-data/start-the-sql-server-import-and-export-wizard
- https://learn.microsoft.com/sql/integration-services/import-export-data/welcome-to-sql-server-import-and-export-wizard
- https://learn.microsoft.com/sql/integration-services/import-export-data/choose-a-data-source-sql-server-import-and-export-wizard
- https://learn.microsoft.com/sql/integration-services/import-export-data/choose-a-destination-sql-server-import-and-export-wizard
- https://learn.microsoft.com/sql/integration-services/import-export-data/connect-to-a-sql-server-data-source-sql-server-import-and-export-wizard
- https://learn.microsoft.com/sql/integration-services/import-export-data/connect-to-a-flat-file-data-source-sql-server-import-and-export-wizard
- https://learn.microsoft.com/sql/integration-services/import-export-data/specify-table-copy-or-query-sql-server-import-and-export-wizard
- https://learn.microsoft.com/sql/integration-services/import-export-data/provide-a-source-query-sql-server-import-and-export-wizard
- https://learn.microsoft.com/sql/integration-services/import-export-data/select-source-tables-and-views-sql-server-import-and-export-wizard
- https://learn.microsoft.com/sql/integration-services/import-export-data/configure-flat-file-destination-sql-server-import-and-export-wizard
- https://learn.microsoft.com/sql/integration-services/import-export-data/column-mappings-sql-server-import-and-export-wizard
- https://learn.microsoft.com/sql/integration-services/import-export-data/review-data-type-mapping-sql-server-import-and-export-wizard
- https://learn.microsoft.com/sql/integration-services/import-export-data/save-and-run-package-sql-server-import-and-export-wizard
- https://learn.microsoft.com/sql/integration-services/import-export-data/complete-the-wizard-sql-server-import-and-export-wizard
- https://learn.microsoft.com/sql/integration-services/import-export-data/performing-operation-sql-server-import-and-export-wizard
