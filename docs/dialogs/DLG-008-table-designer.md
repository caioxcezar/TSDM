# DLG-008 Table Designer

## 1. ID & name
`DLG-008` Table Designer

## 2. Purpose
A document window for creating a table or changing an existing one: columns, data types,
nullability, column properties, primary key, relationships, indexes/keys and check constraints.

## 3. Phase / Priority
Phase 1. Priority: must for the column grid, column properties (general, default, identity,
computed), primary key, save with name prompt, change-script generation. Should for the
Relationships, Indexes/Keys and Check Constraints dialogs. Could for column reordering by drag
and "Generate Change Script".

## 4. Layout
Document tab. Title (from the reference screenshot): `<server>.<database> - <schema>.<table>`
with `*` when modified; a new table is `dbo.Table_1` (numbered per session).

```
| srv01.Sales - dbo.Table_1*  📌 X |
+---+-------------------+------------------+-------------+
|   | Column Name       | Data Type        | Allow Nulls |
+---+-------------------+------------------+-------------+
| 🔑| CustomerId        | int              |     [ ]     |
| ▶ | Name              | nvarchar(50)   ▾ |     [x]     |
|   |                   |                  |     [ ]     |   empty row for a new column
+---+-------------------+------------------+-------------+
|═══════════════════════ splitter ════════════════════════|
| [Column Properties]                                      |
| [▤][A↓]                                                  |
| ⊟ (General)                                              |
|     (Name)                    | Name                     |
|     Allow Nulls               | Yes                      |
|     Data Type                 | nvarchar                 |
|     Default Value or Binding  |                          |
|     Length                    | 50                       |
| ⊟ Table Designer                                         |
|     Collation                 | <database default>       |
|   ⊞ Computed Column Specification |                      |
|     Condensed Data Type       | nvarchar(50)             |
|     Description               |                          |
|   ⊞ Identity Specification    | No                       |
|     Is Sparse                 | No                       |
|     RowGuid                   | No                       |
+----------------------------------------------------------+
| (General)                                                |  description pane
+----------------------------------------------------------+
```

While the designer is active:
- A **Table Designer** menu appears in the menu bar between Project and Tools; the Query menu is
  hidden (T-DESIGNER). In TSDM it takes Query's slot after View (SH-002).
- On first use the tab opens empty (light gray) for about 20–30 s while the designer loads, with
  a busy cursor and no progress text; TSDM shows a spinner in the empty tab instead.
- The **Table Designer** toolbar is shown.
- The Properties window (F4) shows **table** properties.

## 5. Controls

### Column grid
| Control | Type | Default | Behavior |
| --- | --- | --- | --- |
| Row selector | 20 px cell | — | `▶` current row; key glyph for primary key columns. Click selects the row; Ctrl/Shift for multi-row; drag to reorder (could). |
| Column Name | text | empty | Required for a non-empty row; unique within the table; max 128 chars. |
| Data Type | editable combo | `nchar(10)` when a name is typed first (as the screenshot shows) | List of system types with default length/precision, e.g. `bigint`, `binary(50)`, `bit`, `char(10)`, `date`, `datetime`, `datetime2(7)`, `datetimeoffset(7)`, `decimal(18, 0)`, `float`, `geography`, `geometry`, `hierarchyid`, `image`, `int`, `money`, `nchar(10)`, `ntext`, `numeric(18, 0)`, `nvarchar(50)`, `nvarchar(MAX)`, `real`, `smalldatetime`, `smallint`, `smallmoney`, `sql_variant`, `text`, `time(7)`, `timestamp`, `tinyint`, `uniqueidentifier`, `varbinary(50)`, `varbinary(MAX)`, `varchar(50)`, `varchar(MAX)`, `xml`, then user-defined types as `name:schema` †. The user may type `varchar(120)` or `decimal(10,2)` directly. |
| Allow Nulls | check box | checked | Unchecked automatically for primary key and identity columns. |

### Column Properties tab (documented names)
| Category | Property | Editor | Notes |
| --- | --- | --- | --- |
| (General) | (Name) | text | Mirrors grid. |
| | Allow Nulls | Yes/No | Mirrors grid. |
| | Data Type | drop-down | Type name without size. |
| | Default Value or Binding | editable combo | Expression, e.g. `(getdate())`, `((0))`, or a global default chosen from the drop-down (documented). |
| | Length | number | For char/binary types; gray otherwise. |
| | Precision, Scale | numbers | For decimal/numeric (Scale also for time/datetime2/datetimeoffset). |
| Table Designer | Collation | text + `[...]` | `<database default>` unless changed; `[...]` opens a collation picker. Character types only. |
| | Computed Column Specification ▸ (Formula), Is Persisted | text, Yes/No | A formula makes the Data Type cell read-only. |
| | Condensed Data Type | text | e.g. `nvarchar(50)`; editable, parsed back into type/length. |
| | Description | text | Stored as extended property `MS_Description`. |
| | Deterministic, Indexable, Is Columnset, Size | read-only | Gray. Size is the byte size; `varchar(max)` shows -1 (documented). |
| | Identity Specification ▸ (Is Identity), Identity Increment, Identity Seed | Yes/No, numbers (blank = 1; documented) | Only for numeric types; one identity column per table, selectable also through the table property Identity Column (documented). |
| | Is Sparse | Yes/No | |
| | RowGuid | Yes/No | uniqueidentifier only. |
| | Full-text Specification ▸ (Is Full-text Indexed, Full-text type column, Language, Statistical Semantics); Has Non-SQL Server Subscriber; Is DTS-published; Is Merge-published; Is Not For Replication; Is Replicated | — | Documented, but shown read-only in TSDM (full-text and replication editing are out of scope). |

TSDM presentation: the pane uses the shared property grid (SH-008). The ▸ sub-properties of
Identity Specification and Computed Column Specification are indented rows directly under their
summary row, which shows `Yes`/`No` or the formula; they are always visible rather than collapsed.
Properties that do not apply to the current type stay listed but read-only (gray). Text values are
applied on Enter or when the editor loses focus, and an invalid value shows the validation message
and reverts. The empty new-column row shows no properties. Default Value or Binding is a plain
text box and Collation has no `[...]` picker yet; type the expression or collation name.

### Table properties (Properties window, documented names)
(Identity) Name, Database Name, Description (`...` editor), Schema (drop-down of schemas), Server
Name; Table Designer: Identity Column (numeric columns only), Is Indexable, Is Replicated; Regular
Data Space Specification: (Data Space Type), Filegroup or Partition Scheme Name, Partition Column
List (`...`); Row GUID Column; Text/Image Filegroup (all documented).

### Table Designer toolbar (TB-TABLEDESIGNER)
Icon buttons, left to right: `Set Primary Key` (framed when the current row is the key) ·
`Relationships` · `Manage Indexes and Keys` · `Manage Check Constraints` · `Generate Change Script`
(disabled until modified). Tooltip texts were not read; TSDM uses the menu labels.

## 6. Menus & context menus

### Table Designer menu and row context menu (M-TABLEDESIGNER, T-COLGRID-CTX)
Captured reference order (every row has an icon): Set Primary Key / Remove Primary Key · Insert
Column · Delete Column · --- · Relationships... · Indexes/Keys... · Fulltext Index... · XML
Indexes... · Check Constraints... · Spatial Indexes... · --- · Generate Change Script... ; the
context menu adds --- · Properties (Alt+Enter). TSDM:

| # | Item | Shortcut | Enabled when |
| --- | --- | --- | --- |
| 1 | Set Primary Key / Remove Primary Key | | row(s) selected; label reads Remove when the current row is part of the key |
| 2 | Insert Column | | row selected (inserts an empty row above) |
| 3 | Delete Column | | row(s) selected |
| --- | | | |
| 4 | Relationships... | | always |
| 5 | Indexes/Keys... | | always |
| 6 | Check Constraints... | | always |
| --- | | | |
| 7 | Generate Change Script... | | table modified (disabled otherwise, as captured) |
| --- | | | |
| 8 | Properties (context menu only) | Alt+Enter | always (opens table properties in the Properties window) |

(Fulltext Index... — disabled without a full-text catalog — XML Indexes... and Spatial Indexes...
are omitted; their dialogs only say `You need to select a single column with a data type of XML
to create an XML index.` / `… of Spatial to create an Spatial index.` when no such column is
current.)

### Sub-dialogs (should)
All three share one captured layout (T-RELATIONSHIPS, T-INDEXESKEYS, T-CHECKCONSTRAINTS):
resizable modal ≈ 490×330 with `?` and close buttons; list captioned `Selected <thing>:` on the
left with `Add` / `Delete` under it; a read-only description box at the top right
(`Editing properties for existing relationship.` / `… primary/unique key or index.` /
`… check constraint.`); a property grid below it; `Close` (default) at the bottom right. No
OK/Cancel: edits stay in the designer until the table is saved. Property labels are cut at the
grid's column width in the reference (`Check Existing Data On Creat…`); TSDM widens the column.

| Dialog | Left list | Property grid rows |
| --- | --- | --- |
| Foreign Key Relationships | `FK_<table>_<reftable>*` | (General) Check Existing Data On Creation Or Re-Enabling; Tables And Columns Specification `[...]` (opens Tables and Columns: Relationship name, Primary key table + columns, Foreign key table + columns). Identity: (Name), Description. Table Designer: Enforce Foreign Key Constraint; INSERT And UPDATE Specification ▸ Delete Rule, Update Rule (No Action / Cascade / Set Null / Set Default). |
| Indexes/Keys | `PK_<table>`, `IX_<table>*` (caption `Selected Primary/Unique Key or Index:`) | (General) Columns `[...]` (shown as `CustomerId (ASC)`), Is Unique, Type (Index / Unique Key / Primary Key). Table Designer also shows Data Space Specification (`PRIMARY`). Identity: (Name), Description. Table Designer: Create As Clustered, Fill Specification ▸ Fill Factor, Pad Index; Ignore Duplicate Keys; Included Columns `[...]`; Is Disabled; Re-compute Statistics; Filter. |
| Check Constraints | `CK_<table>*` | (General) Expression `[...]`. Identity: (Name), Description. Table Designer: Check Existing Data On Creation Or Re-Enabling, Enforce For INSERTs And UPDATEs. |

## 7. Behavior

### New table
1. Tables ▸ New ▸ Table... opens an empty designer `dbo.Table_<n>`.
2. The user adds rows. Tab moves Column Name → Data Type → Allow Nulls → next row.
3. Save (File ▸ Save `<table name>`, Ctrl+S) or closing with changes opens **Choose Name**: a
   text box for the table name, pre-filled with `Table_<n>`, OK/Cancel (documented). The schema
   comes from the table property **Schema**, set by right-clicking the designer pane ▸
   Properties; the default is `dbo` (documented).
4. After saving, the tab title shows the real name and the Tables folder refreshes.

TSDM presentation (OQ-021 best guesses †): Choose Name is titled `Choose Name` with the prompt
`Enter a name for the table:`; OK is disabled while the name is blank. Saving a table without any
named column shows `Add at least one column before saving the table.` instead of the prompt. The
creation runs as the §9 `CREATE TABLE`, then the primary key, then one `sp_addextendedproperty`
per column Description, all in one transaction in the table's database. A failure rolls back and
reports `Unable to create table '<name>'. No changes were saved.` with the server error, and the
designer keeps its `Table_<n>` title and modified state. Save, Save All and the close prompt's
Save use the same path. A successful creation establishes the baseline for edits made in that tab.

### Primary key
Set Primary Key makes the selected rows (or the current row) the key, replacing any previous key,
and clears their Allow Nulls. The key glyph replaces the `▶` marker in the row selector. When
the current row is part of the key, the command reads Remove Primary Key and removes the whole
key; Allow Nulls stays cleared. Computed columns and the empty new-column row cannot join the key.
With **Warn on null primary keys** on, setting a key over columns that allow nulls first asks
`One or more columns selected for the primary key allow nulls. Clear Allow Nulls on those columns
and set the primary key?` (Yes/No) †. The constraint is named `PK_<table>` and created
`CLUSTERED`.

### Existing table (Design)
1. Opens from Object Explorer ▸ table ▸ Design. The draft starts from the table's columns and
   primary key. Existing indexes and other constraints are left in place by the in-place save.
   Editing relationships, indexes and check constraints belongs to their respective sub-dialogs.
2. Edits are collected in memory. Save computes the change from the loaded or last saved schema
   and applies it to the table in its database. SQL Server names default constraints added by
   an in-place save, and TSDM records those names in the saved baseline for later edits.

### Save and change script
1. On Save TSDM computes the difference and generates a change script.
2. **In-place changes** use `ALTER TABLE`: add column at the end; rename (`sp_rename`); widen a
   type; change default; add/drop constraints, keys, indexes.
3. **Changes that require re-creation** (documented list): adding a column in the middle,
   dropping a column †, changing nullability, reordering columns, changing a column's data
   type. (TSDM uses `ALTER TABLE … ALTER COLUMN`/`DROP COLUMN` where the engine allows and only
   re-creates for mid-table insert and reorder, identity changes and computed changes †.)
   Re-creation = create `Tmp_<name>`, copy data with `INSERT … SELECT` (with
   `IDENTITY_INSERT` when needed), drop old, rename, recreate keys/indexes/constraints/
   triggers/permissions, all in one transaction.
   TSDM presentation (OQ-021 best guesses †): the new table takes the final column names, and
   each column is copied from its current name. The recreated keys, indexes, foreign keys,
   permissions and extended properties follow renamed columns. Bracketed column names in check
   constraints, index filters and unchanged computed formulas are renamed too. Trigger bodies
   are recreated as stored. Named default constraints are dropped from the old table first and reused
   for unchanged defaults; changed or new defaults get server-generated names, as in place.
   Identity, computed and `rowversion` columns are handled as in §9; new columns are filled by
   their defaults. Data space, data compression and lock escalation are kept. Keys, rowstore
   indexes, check constraints and foreign keys keep their options, including disabled and
   `NOCHECK` states. Triggers keep their SET options, disabled state and First/Last order.
   Object and column permissions are kept, as are extended properties on the table, its columns
   and the recreated objects. Objects on deleted columns are not recreated.
   Statistics created by users are not recreated.
4. Option **Prevent saving changes that require table re-creation** (default on; documented):
   when on and a re-creation is needed, Save fails with a message naming the option; nothing is
   executed. When it is off, TSDM rebuilds the table unless it uses something the rebuild cannot
   reproduce. In that case Save names the reason and nothing is executed †. The reasons are
   partitioning; XML, spatial, columnstore or hash indexes; a full-text index; change tracking or
   change data capture; replication; encrypted or CLR triggers; bound defaults or rules; and
   schema-bound views or functions that reference the table.
5. Option **Warn about tables affected** (documented): before saving a change that touches other
   tables (relationships), a dialog lists the tables and asks Yes/No.
6. Option **Warn on null primary keys** (documented): warns when a column chosen for the
   primary key allows nulls (TSDM then clears Allow Nulls on Yes).
7. Option **Warn about difference detection** (documented): if the table changed in the
   database since the designer loaded, Save lists the conflict and asks to overwrite or cancel.
8. Option **Auto generate change scripts** (documented): on Save, first show the Save Change
   Script dialog (script preview, `Automatically generate change script on every save` check
   box, Yes = save script to file, No = continue without file).
9. **Generate Change Script...** shows the script preview without applying.
9a. **Save Change Script** dialog (T-CHANGESCRIPT): title `Save Change Script`, warning icon,
    question `Do you want to save this change script to a text file?`, read-only scrolling text
    box starting with `/* To prevent any potential data loss issues, you should review this script
    in detail before r…` (the rest of the line was cut off in the capture) then
    `BEGIN TRANSACTION` and the session SET options, check box `Automatically generate change
    script on every save` (off), buttons `Yes` (default) and `No`.
10. The script runs in a transaction with the options timeout (**Transaction time-out after**,
    default 30 s; **Override connection string time-out value for table designer updates**, on).
    Failure rolls back, shows a Post-Save Notifications dialog listing each step and the error
    †, and the designer stays modified. TSDM lists the SQL statements marked rolled back,
    failed or skipped and includes the SQL Server diagnostic. Correcting the draft and saving
    again computes the change from the last successful baseline.
11. Not supported: memory-optimized, temporal (history) editing, graph, external and
    partitioned-table repartitioning. Opening such a table shows the columns read-only with a
    banner explaining †.

### Validation while editing
- Duplicate column name → message when leaving the cell; the cell reverts.
- Invalid type text → message "Invalid data type."
- Deleting a column used by a key/index/constraint asks to remove those as well.

### Closing
Modified → the standard prompt (T-SAVEPROMPT): heading `Save changes to the following items?`,
list item `<server>.<database> - <schema>.<table>*` (`DESKTOP-9OIGKR1.TSDM_Capture -
dbo.Customer*`), buttons `Save`, `Don't Save`, `Cancel`. After any change the tab title shows
`*` (T-MODIFIED).

## 8. Keyboard shortcuts
Ctrl+S save · Tab/Shift+Tab next/previous cell · F6 switch between column grid and Column
Properties · Del on selected rows deletes columns · Insert inserts a row † · Alt+Down opens the
Data Type list · Space toggles Allow Nulls.

## 9. SQL it runs
Read: `sys.tables`, `sys.columns`, `sys.types`, `sys.identity_columns`, `sys.computed_columns`,
`sys.default_constraints`, `sys.key_constraints`, `sys.indexes`, `sys.index_columns`,
`sys.foreign_keys`, `sys.foreign_key_columns`, `sys.check_constraints`,
`sys.extended_properties`, `sys.triggers`, `sys.database_permissions`, `sys.schemas`.

Create (new table):
```sql
CREATE TABLE dbo.Customers
	(
	CustomerId int NOT NULL IDENTITY (1, 1),
	Name nvarchar(50) NULL,
	CreatedAt datetime2(7) NOT NULL CONSTRAINT DF_Customers_CreatedAt DEFAULT (sysutcdatetime())
	)  ON [PRIMARY]
GO
ALTER TABLE dbo.Customers ADD CONSTRAINT PK_Customers PRIMARY KEY CLUSTERED (CustomerId)
GO
```
Change (in place):
```sql
BEGIN TRANSACTION
ALTER TABLE dbo.Customers ADD Email nvarchar(256) NULL
ALTER TABLE dbo.Customers ALTER COLUMN Name nvarchar(100) NULL
EXECUTE sp_rename N'dbo.Customers.Name', N'FullName', 'COLUMN'
COMMIT
```
Re-creation: `CREATE TABLE dbo.Tmp_Customers (…)`; `SET IDENTITY_INSERT dbo.Tmp_Customers ON`;
`INSERT INTO dbo.Tmp_Customers (…) SELECT … FROM dbo.Customers WITH (HOLDLOCK TABLOCKX)`;
`DROP TABLE dbo.Customers`; `EXECUTE sp_rename N'dbo.Tmp_Customers', N'Customers', 'OBJECT'`;
then keys, indexes, FKs (both directions), triggers, permissions.

## 10. Linux adaptation
None.

## 11. Acceptance criteria
- [ ] Tables ▸ New ▸ Table... opens a tab titled `<server>.<db> - dbo.Table_1` with an empty three-column grid: Column Name, Data Type, Allow Nulls.
- [ ] Typing a column name and tabbing fills Data Type with `nchar(10)` and checks Allow Nulls.
- [ ] The Data Type list contains the standard types with default sizes and accepts typed values such as `varchar(120)`.
- [ ] Selecting a row shows its Column Properties with categories (General) and Table Designer.
- [ ] Set Primary Key puts a key glyph on the row and unchecks Allow Nulls.
- [ ] Setting (Is Identity) to Yes on an int column scripts `IDENTITY (1, 1)`.
- [ ] Ctrl+S on a new table asks for a table name and then creates the table; the tab title and the Tables folder update.
- [ ] Design on an existing table loads its columns; adding a column at the end and saving runs a single `ALTER TABLE … ADD`.
- [ ] Inserting a column in the middle with the "prevent re-creation" option on refuses to save and names the option; with it off, the table is rebuilt and data is preserved.
- [ ] Generate Change Script shows the script without executing it.
- [ ] A failing save rolls back completely and leaves the designer modified.
- [ ] Closing a modified designer prompts to save.
- [ ] The Table Designer menu and toolbar are visible only while a designer tab is active.

## 12. Dependencies
DLG-002, DLG-010, SH-002, SH-006, SH-008, OE-004.

## 13. Sources
- Reference captures (version 22.12, 2026-11-16): `docs/reference-captures/table-designer.md` T-DESIGNER-OPEN, T-DESIGNER, M-TABLEDESIGNER, T-COLGRID-CTX, TB-TABLEDESIGNER, T-RELATIONSHIPS, T-INDEXESKEYS, T-XMLINDEXES, T-CHECKCONSTRAINTS, T-SPATIALINDEXES, T-MODIFIED, T-CHANGESCRIPT, T-SAVEPROMPT; `options.md` Designers ▸ Table Options.
- https://learn.microsoft.com/ssms/visual-db-tools/design-tables-visual-database-tools (screenshots `new-table.png`, `new-table2.png`, `update-table.png`)
- https://learn.microsoft.com/ssms/visual-db-tools/column-properties-visual-database-tools
- https://learn.microsoft.com/ssms/visual-db-tools/table-properties-visual-database-tools
- https://learn.microsoft.com/ssms/menu-help/options-designers-table-and-database-designers-page
- https://learn.microsoft.com/ssms/visual-db-tools/visual-database-tools
- https://learn.microsoft.com/sql/relational-databases/tables/create-tables-database-engine
