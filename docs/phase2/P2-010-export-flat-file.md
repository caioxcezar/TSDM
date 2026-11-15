# P2-010 Export data to flat file

## 1. ID & name
`P2-010` Export Data wizard (flat-file destination only)

## 2. Purpose
Exports the rows of a table, view or query to a delimited text file.

## 3. Phase / Priority
Phase 2. Priority: could.

The reference's general Import and Export wizard is part of its integration-services tooling,
which is out of scope, and the project brief asks only for the flat-file wizards. Its
documentation lives outside the folders read for this spec. Everything in this file is therefore
`UNSPECIFIED (OQ-046)`: a TSDM design shaped to mirror P2-009, not a copy of the reference
wizard.

## 4. Layout
Wizard frame (DLG-002 §4.2), title `Export Data '<database>'`. Steps: **Introduction**,
**Choose Source**, **Configure Flat File**, **Preview**, **Summary**, **Results**.

```
Choose Source
| (•) Table or view:   [dbo.Customers                         ▾]              |
| ( ) Query:                                                                   |
|     +--------------------------------------------------------------------+  |
|     | SELECT ...                                                         |  |
|     +--------------------------------------------------------------------+  |
|                                                              [ Parse ]      |

Configure Flat File
| File name:        [~/Documents/Customers.csv              ] [ Browse... ]   |
| Format:           (•) Delimited   ( ) Fixed width                           |
| Column delimiter: [Comma {,}      ▾]    Row delimiter: [{LF}          ▾]    |
| Text qualifier:   ["              ]     Encoding:      [UTF-8         ▾]    |
| [x] Column names in the first data row                                      |
| NULL values as:   [(empty)        ▾]    Date format:   [ISO 8601      ▾]    |
```

## 5. Controls
| Control | Default | Notes |
| --- | --- | --- |
| Table or view | the node the wizard was started from, if any | Lists tables and views of the database. |
| Query + Parse | empty | Parse runs a syntax check (QE-003 mechanism). |
| File name | `<Documents>/<object>.csv` | Overwrite confirmation by the chooser. |
| Column delimiter | Comma | Comma, Semicolon, Tab, Vertical bar, custom. |
| Row delimiter | LF | LF, CR LF. |
| Text qualifier | `"` | Applied when a value contains the delimiter, the qualifier or a line break; qualifier doubled inside values. |
| Encoding | UTF-8 | UTF-8, UTF-8 with signature, UTF-16 LE, Windows-1252. |
| Column names in the first data row | on | |
| NULL values as | (empty) | (empty) or `NULL`. |

## 6. Menus & context menus
None.

## 7. Behavior
1. Start: database ▸ Tasks ▸ Export Data...; also table/view ▸ Tasks ▸ Export Data... † with
   the source preselected.
2. Preview shows the first 50 rows as they will be written.
3. Finish streams rows from the server to the file with a progress counter; Cancel stops and
   deletes the partial file.
4. Value formatting follows RS-001 rendering, except: no truncation; binary as hex; dates per
   the chosen format.
5. Errors (query error, disk full) are shown on the Results page; the partial file is removed.

## 8. Keyboard shortcuts
Wizard keys (DLG-002).

## 9. SQL it runs
`SELECT * FROM [schema].[object]` or the user's query, read with a forward-only reader on a
dedicated connection.

## 10. Linux adaptation
Row delimiter defaults to LF; the file is written on the client machine.

## 11. Acceptance criteria
- [ ] Tasks ▸ Export Data... opens the wizard; a table can be chosen as the source.
- [ ] The exported CSV has a header row and one line per table row, with values containing commas quoted.
- [ ] Choosing Tab as delimiter and CR LF as row delimiter is reflected in the file.
- [ ] A query source exports exactly the query's result.
- [ ] Cancel during export leaves no file.
- [ ] A 1,000,000-row export completes without loading all rows into memory.

## 12. Dependencies
DLG-002, RS-001, RS-002, OE-004.

## 13. Sources
- https://learn.microsoft.com/sql/relational-databases/import-export/import-flat-file-wizard (mentions the general import/export wizard as the alternative; menu position)
- https://learn.microsoft.com/ssms/scripting/generate-and-publish-scripts-wizard (wizard frame conventions)
