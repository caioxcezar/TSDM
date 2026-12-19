-- Create View
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE OR ALTER VIEW <schema_name, sysname, dbo>.<view_name, sysname, MyView>
AS
SELECT <column_list, , Id, Name>
FROM <schema_name, sysname, dbo>.<table_name, sysname, MyTable>;
GO
