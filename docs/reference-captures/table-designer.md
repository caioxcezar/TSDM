# Reference captures: Table Designer

Facts transcribed from the running reference app, version 22.12 (build 22.12.12405.243), English
(United States) UI, on 2026-11-16, designing the existing table `TSDM_Capture.dbo.Customer`.
Nothing was saved: the one property edit made to see the "modified" state was discarded.
Screenshots are local only (`research/captures/`, not committed).

## T-DESIGNER-OPEN, T-DESIGNER — opening
Object Explorer ▸ table ▸ `Design`. A document tab opens at once, titled
`DESKTOP-9O...o.Customer` (full title `<server>.<database> - <schema>.<table>`, elided in the
middle), and stays empty (light gray, with the splitter already drawn) for about 20–30 s on
first use while the designer loads; the mouse shows the busy cursor. No progress text.

While the designer is active:
- A `Table Designer` menu appears in the menu bar between `Project` and `Tools`; `Query` is
  not shown.
- The `Table Designer` toolbar appears to the right of the Standard toolbar (see TB-TABLEDESIGNER).
- The SQL Editor toolbar is disabled.

## Layout

```
+ DESKTOP-9O...o.Customer  [pin] [x] ----------------------------------------+
|    | Column Name   | Data Type        | Allow Nulls |                       |
| 🔑 | CustomerId    | int              |    [ ]      |                       |
| ▶  | Name          | nvarchar(100)    |    [ ]      |                       |
|    | Email         | varchar(200)     |    [x]      |                       |
|    | ...           |                  |             |                       |
|    |               |                  |    [ ]      |   <- empty new row    |
|============================ splitter ==================================== |
| [Column Properties]                                                        |
| [categorized][alphabetical][property pages]                                |
| v (General)                                                                |
|   (Name)                      | Name                                       |
|   Allow Nulls                 | No                                         |
|   ...                                                                      |
| ------------------------------------------------------------------------- |
| (General)                     <- description pane                          |
+----------------------------------------------------------------------------+
```

### Column grid
| Aspect | Observed |
|--------|----------|
| Columns | `Column Name` (≈ 118 px), `Data Type` (≈ 96 px), `Allow Nulls` (≈ 64 px, centered check box) |
| Row selector | Narrow first column. The primary-key column shows a yellow key icon; the current row shows a black triangle `▶` (the key row shows both, key over triangle) |
| Data type text | As typed in DDL with lengths: `int`, `nvarchar(100)`, `varchar(200)`, `nvarchar(MAX)`, `xml`, `varbinary(MAX)`, `money`, `decimal(9, 4)` (space after the comma), `datetime2(7)`, `date`, `bit`, `uniqueidentifier`. `MAX` is upper case |
| Last row | An empty row with an unchecked Allow Nulls box, for adding a column |
| Current cell on open | `Column Name` of the first column, text selected |
| Default size | The grid takes the top ~60% of the document; the rest of the width is empty light area |

### Column Properties pane
Tab caption `Column Properties`. Toolbar: `Categorized` (selected), `Alphabetical`, and a
disabled `Property Pages` button. Property grid with a description pane under it (shows the
selected item's name in bold).

Properties for `Name` (`nvarchar(100) NOT NULL`), in order; gray = read-only:

| Category | Property (exact) | Value |
|---|---|---|
| (General) | (Name) | `Name` |
| (General) | Allow Nulls | `No` |
| (General) | Data Type | `nvarchar` |
| (General) | Default Value or Binding | (empty) |
| (General) | Length | `100` |
| Table Designer | Collation | `<database default>` |
| Table Designer | Computed Column Specification | (expandable, empty) |
| Table Designer | Condensed Data Type | `nvarchar(100)` |
| Table Designer | Description | (empty) |
| Table Designer | Deterministic | `Yes` (gray) |
| Table Designer | DTS-published | `No` (gray) |
| Table Designer | Full-text Specification | `No` (expandable, bold) |
| Table Designer | Has Non-SQL Server Subscriber | `No` (gray) |
| Table Designer | Identity Specification | `No` (expandable, bold) |
| Table Designer | Indexable | `Yes` (gray) |
| Table Designer | Is Columnset | `No` (gray) |
| Table Designer | Is Sparse | `No` (gray) |
| Table Designer | Merge-published | `No` (gray) |
| Table Designer | Not For Replication | `No` (gray) |
| Table Designer | Replicated | `No` (gray) |
| Table Designer | RowGuid | `No` (gray) |
| Table Designer | Size | `200` (gray; bytes) |

For the `int` primary-key column, `Allow Nulls` is gray `No` and there is no `Length` row.
Editing `Description` shows a `...` button at the right of the value cell.

## M-TABLEDESIGNER — Table Designer menu
Screenshot: research/captures/M-TABLEDESIGNER.png (local only). Each row has an icon.

Current row = the primary-key column (`CustomerId`):
| # | Label (exact) | State |
|---|---------------|-------|
| 1 | Remove Primary Key | enabled |
| 2 | Insert Column | enabled |
| 3 | Delete Column | enabled |
| — | separator | |
| 4 | Relationships... | enabled |
| 5 | Indexes/Keys... | enabled |
| 6 | Fulltext Index... | disabled (no full-text catalog) |
| 7 | XML Indexes... | enabled |
| 8 | Check Constraints... | enabled |
| 9 | Spatial Indexes... | enabled |
| — | separator | |
| 10 | Generate Change Script... | disabled while nothing is modified; enabled after a change |

With a non-key row current, row 1 reads `Set Primary Key`.

## T-COLGRID-CTX — column grid context menu (row `Name`)
Screenshot: research/captures/T-COLGRID-CTX.png (local only). Same items as the menu, plus
`Properties` (shortcut `Alt+Enter`) after a separator:
`Set Primary Key`, `Insert Column`, `Delete Column` — `Relationships...`, `Indexes/Keys...`,
`Fulltext Index...` (disabled), `XML Indexes...`, `Check Constraints...`, `Spatial Indexes...` —
`Generate Change Script...` (disabled) — `Properties   Alt+Enter`.

## TB-TABLEDESIGNER — Table Designer toolbar
Icon buttons, left to right: Set/Remove Primary Key (key; framed when the current row is the
key), Relationships, Manage Indexes and Keys, Manage Check Constraints (shown as a grid icon),
Generate Change Script (disabled until modified), `...` overflow. Tooltips not read.

## Sub-dialogs (opened from the menu, closed with Close / Esc, nothing changed)

All four share one layout: a resizable modal dialog ≈ 490×330, title + `?` help button + close
button; a list on the left (≈ 150 px) captioned `Selected <thing>:`, a read-only description box
at the top right, a property grid below it, `Add` and `Delete` buttons under the list, and a
`Close` button (default) at the bottom right. There is no OK/Cancel: changes stay in the
designer until the table is saved.

### T-RELATIONSHIPS — Foreign Key Relationships
Screenshot: research/captures/T-RELATIONSHIPS.png (local only)
Title `Foreign Key Relationships`; list caption `Selected Relationship:`; list shows
`FK_Order_Customer` (the FK from `dbo.Order` that references this table). Description:
`Editing properties for existing relationship.` Property grid:
| Category | Property | Value |
|---|---|---|
| (General) | Check Existing Data On Creation Or Re-Enabling | `Yes` (label cut at the column width: `Check Existing Data On Creat…`) |
| (General) | Tables And Columns Specification | (expandable) |
| Identity | (Name) | `FK_Order_Customer` |
| Identity | Description | (empty) |
| Table Designer | Enforce For Replication | `Yes` |
| Table Designer | Enforce Foreign Key Constraint | `Yes` |
| Table Designer | INSERT And UPDATE Specification | (expandable) |

### T-INDEXESKEYS — Indexes/Keys
Screenshot: research/captures/T-INDEXESKEYS.png (local only)
Title `Indexes/Keys`; list caption `Selected Primary/Unique Key or Index:`; list
`PK_Customer`, `UQ_Customer_Email`. Description `Editing properties for existing primary/unique
key or index.` Properties of `PK_Customer`:
| Category | Property | Value |
|---|---|---|
| (General) | Columns | `CustomerId (ASC)` |
| (General) | Is Unique | `Yes` (gray) |
| (General) | Type | `Primary Key` (gray) |
| Identity | (Name) | `PK_Customer` |
| Identity | Description | (empty) |
| Table Designer | Create As Clustered | `Yes` |
| Table Designer | Data Space Specification | `PRIMARY` (expandable) |
| Table Designer | Fill Specification | (expandable) |
| … | (more rows below the visible area) | |

### T-XMLINDEXES — XML Indexes
Screenshot: research/captures/T-XMLINDEXES.png (local only)
Title `XML Indexes`; list caption `Selected XML Index:` (empty); `Add` and `Delete` disabled;
property grid empty. Description text when the current row is not an `xml` column:
`You need to select a single column with a data type of XML to create an XML index.`

### T-CHECKCONSTRAINTS — Check Constraints
Screenshot: research/captures/T-CHECKCONSTRAINTS.png (local only)
Title `Check Constraints`; list caption `Selected Check Constraint:`; list `CK_Customer_Balance`.
Description `Editing properties for existing check constraint.`
| Category | Property | Value |
|---|---|---|
| (General) | Expression | `([Balance]>=(0))` |
| Identity | (Name) | `CK_Customer_Balance` |
| Identity | Description | (empty) |
| Table Designer | Check Existing Data On Creation Or Re-Enabling | `Yes` (label cut) |
| Table Designer | Enforce For INSERTs And UPDATEs | `Yes` (label cut) |
| Table Designer | Enforce For Replication | `Yes` |

### T-SPATIALINDEXES — Spatial Indexes
Screenshot: research/captures/T-SPATIALINDEXES.png (local only)
Title `Spatial Indexes`; list caption `Selected Spatial Index:` (empty); `Add`/`Delete`
disabled. Description: `You need to select a single column with a data type of Spatial to create
an Spatial index.` (sic: "an Spatial").

### Fulltext Index
Disabled on this server (no full-text catalog); not captured.

## Modified state, change script and closing

### T-MODIFIED
Screenshot: research/captures/T-MODIFIED.png (local only)
After editing a property, the tab title gains `*` (`DESKTOP-9O...o.Customer*`) and
`Generate Change Script...` becomes enabled. Nothing is sent to the server until Save.

### T-CHANGESCRIPT — Save Change Script
Screenshot: research/captures/T-CHANGESCRIPT.png (local only)
Opened by Table Designer ▸ Generate Change Script...
- Title `Save Change Script`, with `?` and close buttons; ≈ 397×318.
- Yellow warning-triangle icon and the question `Do you want to save this change script to a
  text file?`
- A read-only, scrollable text box with the script. First lines:
  ```
  /* To prevent any potential data loss issues, you should review this script in detail before r…
  BEGIN TRANSACTION
  SET QUOTED_IDENTIFIER ON
  SET ARITHABORT ON
  SET NUMERIC_ROUNDABORT OFF
  SET CONCAT_NULL_YIELDS_NULL ON
  SET ANSI_NULLS ON
  SET ANSI_PADDING ON
  SET ANSI_WARNINGS ON
  COMMIT
  BEGIN TRANSACTION
  GO
  DECLARE @v sql_variant
  …
  ```
  (A description change is scripted through an extended property, declared with
  `DECLARE @v sql_variant`.)
- Check box `Automatically generate change script on every save` (unchecked).
- Buttons `Yes` (default) and `No`. Answered `No`.

### T-SAVEPROMPT — closing the modified designer
Screenshot: research/captures/T-SAVEPROMPT.png (local only)
Same modern prompt as MSG-CLOSE-MODIFIED:
- Heading `Save changes to the following items?`
- List item: `DESKTOP-9OIGKR1.TSDM_Capture - dbo.Customer*`
- Buttons `Save` (default, accent), `Don't Save`, `Cancel`.

The session ended (the machine restarted) while this prompt was open, so the table was not
saved; confirmed afterwards on the server (`TSDM_Capture.sys.extended_properties` is empty).
