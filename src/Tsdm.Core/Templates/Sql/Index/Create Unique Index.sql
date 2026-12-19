-- Create Unique Index
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE UNIQUE NONCLUSTERED INDEX <index_name, sysname, UX_MyTable_MyColumn>
ON <schema_name, sysname, dbo>.<table_name, sysname, MyTable> (<column_name, sysname, MyColumn>);
GO
