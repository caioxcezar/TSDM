-- Create Columnstore Index
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE NONCLUSTERED COLUMNSTORE INDEX <index_name, sysname, NCCI_MyTable>
ON <schema_name, sysname, dbo>.<table_name, sysname, MyTable> (<column_list, , MyColumn>);
GO
