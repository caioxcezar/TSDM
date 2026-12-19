-- Create Full-text Index
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE FULLTEXT INDEX ON <schema_name, sysname, dbo>.<table_name, sysname, MyTable>
    (<column_name, sysname, MyColumn> LANGUAGE <language, int, 1033>)
KEY INDEX <key_index_name, sysname, PK_MyTable>
ON <catalog_name, sysname, MyCatalog>
WITH CHANGE_TRACKING AUTO;
GO
