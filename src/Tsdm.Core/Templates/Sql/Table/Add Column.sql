-- Add Column
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
ALTER TABLE <schema_name, sysname, dbo>.<table_name, sysname, MyTable>
ADD <column_name, sysname, NewColumn> <column_type, sysname, int> NULL;
GO
