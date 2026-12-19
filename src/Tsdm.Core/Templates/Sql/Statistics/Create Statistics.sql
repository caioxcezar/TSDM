-- Create Statistics
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE STATISTICS <statistics_name, sysname, ST_MyTable_MyColumn>
ON <schema_name, sysname, dbo>.<table_name, sysname, MyTable> (<column_name, sysname, MyColumn>)
WITH FULLSCAN;
GO
