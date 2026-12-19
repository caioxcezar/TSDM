-- Drop Index
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
DROP INDEX IF EXISTS <index_name, sysname, IX_MyTable_MyColumn>
ON <schema_name, sysname, dbo>.<table_name, sysname, MyTable>;
GO
