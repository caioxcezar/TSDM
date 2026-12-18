# P2-009 Import Flat File wizard

## 1. ID & name
`P2-009` Import Flat File wizard

## 2. Purpose
Loads a delimited or fixed-width text file into a **new** table, inferring columns and types.

## 3. Phase / Priority
Phase 2. Priority: should.

## 4. Layout
Wizard frame (DLG-002 §4.2), title `Import Flat File '<database>'`. Steps (documented):
**Introduction**, **Specify Input File**, **Preview Data**, **Modify Columns**, **Summary**,
**Results**.

```
Specify Input File
| Location of file to be imported:  [~/data/example.csv          ] [ Browse... ]  |
| New table name:                   [example                      ]               |
| Table schema:                     [dbo                         ▾]               |

Modify Columns
| +-------------+-----------------+-------------+-------------+                   |
| | Column Name | Data Type       | Primary Key | Allow Nulls |                   |
| | Id          | int           ▾ | [x]         | [ ]         |                   |
| | Name        | nvarchar(50)  ▾ | [ ]         | [x]         |                   |
| +-------------+-----------------+-------------+-------------+                   |
```

## 5. Controls
| Step | Controls |
| --- | --- |
| Introduction | Text; `[ ] Do not show this starting page again.` (documented) |
| Specify Input File | File path + Browse (filter `*.csv;*.txt`, documented default); New table name (default = file name without extension; must be unique in the schema — Next is blocked otherwise, documented); Table schema drop-down. |
| Preview Data | Read-only grid of the first 50 rows (documented) with detected column names. |
| Modify Columns | Editable grid: Column Name, Data Type (same list as DLG-008), Primary Key, Allow Nulls. Allow Nulls is pre-checked for columns where empty values were seen (documented). Header check boxes toggle a whole column of check boxes. |
| Summary | Server, database, table, file path. |
| Results | Row per operation (`Insert Data`) with status icon; green check on success (documented). |

## 6. Menus & context menus
None.

## 7. Behavior
1. Start: database ▸ Tasks ▸ Import Flat File... (documented position: directly above Import
   Data).
2. **Detection.** The reference uses a program-synthesis library to infer the format. TSDM
   implements its own detector: encoding (Unicode BOM, otherwise UTF-8 with ISO-8859-1 fallback),
   delimiter among `, ; TAB |`
   by consistency across the first 200 lines, quote character `"`, header row (first row all
   text labels while at least one later column has a non-text type), and fixed-width fields
   separated by aligned padding of at least two spaces when no delimiter is consistent.
   Types by sampling up to 10,000 rows: bit, tinyint/smallint/int/bigint, decimal(p,s), float,
   date, time, datetime2, uniqueidentifier, else nvarchar(n) with n = max length rounded up to
   50/100/255/4000/MAX.
3. Finish on Summary: `CREATE TABLE`, then load batches of 10,000 rows using the bulk-copy
   protocol inside one transaction. Results shows a progress bar and the processed row count.
4. Failure (conversion error, constraint): everything rolls back, the table is dropped, Results
   shows the error with the one-based data record number (excluding the header) and a preview of
   its values. TSDM reports the rejected row automatically. The error suggests reviewing column
   types, constraints, and nullability in Modify Columns.
5. Cancel during import rolls back.
6. Only new tables; appending to an existing table is not offered (same as the reference).
7. On success the Tables folder refreshes.

## 8. Keyboard shortcuts
Wizard keys (DLG-002).

## 9. SQL it runs
```sql
CREATE TABLE [dbo].[example] ([Id] int NOT NULL, [Name] nvarchar(50) NULL,
    CONSTRAINT [PK_example] PRIMARY KEY ([Id]));
-- Rows are bulk-copied into a temporary staging table, then inserted into the typed table.
```
Uniqueness check: `SELECT 1 FROM sys.tables WHERE name = @t AND schema_id = SCHEMA_ID(@s)`.

## 10. Linux adaptation
The file is read on the **client** machine with the native file chooser; line endings LF, CR LF
and CR are all accepted.

## 11. Acceptance criteria
- [ ] Tasks ▸ Import Flat File... opens the wizard with the six documented steps.
- [ ] Choosing a CSV fills the table name from the file name; an existing table name blocks Next.
- [ ] Preview shows the first 50 rows with detected headers.
- [ ] Modify Columns allows changing names, types, key and nullability; empty values pre-check Allow Nulls.
- [ ] Finish creates the table and loads all rows; Results shows success.
- [ ] A value that does not fit its column type fails the import, leaves no table behind, and names the row.
- [ ] Semicolon- and tab-delimited files are detected.

## 12. Dependencies
DLG-002, DLG-008 (type list), OE-004.

## 13. Sources
- https://learn.microsoft.com/sql/relational-databases/import-export/import-flat-file-wizard
