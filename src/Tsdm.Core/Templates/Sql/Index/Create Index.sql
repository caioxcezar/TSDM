-- Create Index
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE NONCLUSTERED INDEX <index_name, sysname, IX_MyTable_MyColumn>
ON <schema_name, sysname, dbo>.<table_name, sysname, MyTable> (<column_name, sysname, MyColumn>)
WITH (ONLINE = <online, , OFF>);
GO
