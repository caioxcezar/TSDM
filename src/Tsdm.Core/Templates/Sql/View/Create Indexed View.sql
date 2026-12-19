-- Create Indexed View
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE OR ALTER VIEW <schema_name, sysname, dbo>.<view_name, sysname, MyIndexedView>
WITH SCHEMABINDING
AS
SELECT <group_column, sysname, CategoryId>, COUNT_BIG(*) AS row_count
FROM <schema_name, sysname, dbo>.<table_name, sysname, MyTable>
GROUP BY <group_column, sysname, CategoryId>;
GO
CREATE UNIQUE CLUSTERED INDEX <index_name, sysname, CIX_MyIndexedView>
ON <schema_name, sysname, dbo>.<view_name, sysname, MyIndexedView> (<group_column, sysname, CategoryId>);
GO
