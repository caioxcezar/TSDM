-- Update Statistics
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
UPDATE STATISTICS <schema_name, sysname, dbo>.<table_name, sysname, MyTable>
WITH <sample_option, , FULLSCAN>;
GO
