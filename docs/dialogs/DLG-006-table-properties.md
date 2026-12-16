# DLG-006 Table Properties

## 1. ID & name
`DLG-006` Table Properties dialog

## 2. Purpose
Read-mostly view of a table's facts (identity, storage, row count, compression, partitioning),
plus permissions and extended properties.

## 3. Phase / Priority
Phase 1. Priority: must for General and Storage (read-only); should for Extended Properties;
could for Permissions, Change Tracking, Security Predicates/temporal info.

## 4. Layout
Task dialog (DLG-002), title `Table Properties - <table name>` (name without schema). Pages in
order (captured, D-TABLEPROPS): **General**, **Permissions**, **Change Tracking**, **Storage**,
**Security Predicates**, **Extended Properties**; **FileTable** appears only for FileTables
(`could`). Security Predicates (row-level security) is out of scope. The FileTable page shows FileTable name column
collation, FileTable directory name and FileTable namespace enabled (documented).

Every page except Permissions and Extended Properties is a property grid (SH-008).

### General (documented rows)
| Category | Rows |
| --- | --- |
| Current connection parameters | Database; Server; User |
| Description | Created date; Name; Schema; System object |
| Options | ANSI NULLs; Quoted identifier; Lock Escalation (TABLE default / AUTO / DISABLE; documented values) — editable |
| Replication | Table is replicated |

### Storage (documented rows)
| Category | Rows |
| --- | --- |
| Compression | Compression type (non-partitioned tables only); Partitions using page compression; Partitions not compressed; Partitions using row compression (partitioned tables only) — documented availability rules |
| Filegroup | Text filegroup; Filegroup; Table is partitioned; Filestream filegroup |
| General | Vardecimal storage format is enabled; Index space (MB, 3 decimals); Row count; Data space (MB, 3 decimals) |
| Partitioning (only when partitioned) | Partition column; Partition scheme; Number of partitions; FILESTREAM partition scheme |

### Change Tracking (could)
Rows: Change Tracking (default False; available only when change tracking is enabled for the
database and the table has a primary key; documented); Track Columns Updated (True/False).

### Permissions (could) and Extended Properties
As in DLG-004 / DLG-007, scoped to the table. The column selector switches the Explicit grid
between the whole table and one column. The Effective grid displays any column returned by
the server alongside its permission. Extended Properties header shows Database and Table name.

## 5. Controls

| Control | Type | Default | Enabled when | Behavior |
| --- | --- | --- | --- | --- |
| Property grids | SH-008 control | current values | — | All rows read-only except Lock Escalation and Change Tracking rows. |
| Extended Properties grid | editable Name/Value grid with new-row line | current properties | ALTER permission | Add by typing in the last row; `Delete` button removes the selected row. Name max 128 chars; Value max 7,500 bytes. |
| Delete | button | — | a saved row is selected | |

## 6. Menus & context menus
Property grid menu (SH-008). Script menu (DLG-002).

## 7. Behavior
1. Opened from table ▸ Properties.
2. Storage numbers are computed when the Storage page is first shown (it can be slow on big
   tables; a spinner is shown and the page is cancelable by switching away).
3. OK applies only changed editable values (lock escalation, change tracking, extended
   properties). With nothing changed OK just closes.
4. Structure changes are not made here; they belong to the Table Designer (DLG-008).
5. If the table was dropped meanwhile, opening fails with the error box.

## 8. Keyboard shortcuts
DLG-002.

## 9. SQL it runs
```sql
SELECT t.name, SCHEMA_NAME(t.schema_id), t.create_date, t.is_ms_shipped, t.uses_ansi_nulls,
       t.lock_escalation_desc, t.is_replicated, t.lob_data_space_id, t.filestream_data_space_id
FROM sys.tables AS t WHERE t.object_id = @id;
SELECT OBJECTPROPERTY(@id, 'IsQuotedIdentOn');
SELECT SUM(CASE WHEN index_id < 2 THEN row_count END) AS row_count,
       SUM(CASE WHEN index_id < 2 THEN in_row_data_page_count + lob_used_page_count + row_overflow_used_page_count END) * 8 AS data_kb,
       SUM(used_page_count) * 8 AS used_kb
FROM sys.dm_db_partition_stats WHERE object_id = @id;      -- index space = used - data
SELECT partition_number, data_compression_desc FROM sys.partitions WHERE object_id = @id AND index_id < 2;
SELECT ds.name, ds.type_desc FROM sys.indexes i JOIN sys.data_spaces ds ON ds.data_space_id = i.data_space_id
WHERE i.object_id = @id AND i.index_id < 2;
SELECT name, value FROM sys.extended_properties WHERE class = 1 AND major_id = @id AND minor_id = 0;
SELECT is_track_columns_updated_on FROM sys.change_tracking_tables WHERE object_id = @id;
```
Write:
```sql
ALTER TABLE [dbo].[Customers] SET (LOCK_ESCALATION = AUTO);
ALTER TABLE [dbo].[Customers] ENABLE CHANGE_TRACKING WITH (TRACK_COLUMNS_UPDATED = ON);
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'…', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'Customers';
EXEC sys.sp_updateextendedproperty …;  EXEC sys.sp_dropextendedproperty …;
```

## 10. Linux adaptation
None.

## 11. Acceptance criteria
- [ ] Table ▸ Properties opens `Table Properties - <name>` with pages General, Permissions, Change Tracking, Storage, Extended Properties.
- [ ] General shows Database, Server, User, Created date, Name, Schema, System object, ANSI NULLs, Quoted identifier, Table is replicated.
- [ ] Storage shows Row count, Data space and Index space matching `sp_spaceused` for the table (within rounding).
- [ ] Storage shows the compression type and the filegroup.
- [ ] Partitioning rows appear only for partitioned tables.
- [ ] Adding an extended property and pressing OK stores it; Script shows `sp_addextendedproperty`.
- [ ] All non-editable rows are gray and cannot be changed.
- [ ] OK with no changes executes nothing.

## 12. Dependencies
DLG-002, SH-008, OE-004.

## 13. Sources
- Reference capture (version 22.12, 2026-11-17): `docs/reference-captures/dialogs.md` D-TABLEPROPS (General and Storage rows as listed there).
- https://learn.microsoft.com/sql/relational-databases/tables/table-properties-ssms
- https://learn.microsoft.com/ssms/visual-db-tools/table-properties-visual-database-tools
- https://learn.microsoft.com/ssms/property-pages-in-sql-server-management-studio
