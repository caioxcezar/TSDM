-- Bind Default
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
EXECUTE sp_bindefault
    N'<schema_name, sysname, dbo>.<default_name, sysname, ZeroDefault>',
    N'<table_name, sysname, MyTable>.<column_name, sysname, MyColumn>';
GO
