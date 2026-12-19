-- Bind Rule
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
EXECUTE sp_bindrule
    N'<schema_name, sysname, dbo>.<rule_name, sysname, PositiveRule>',
    N'<table_name, sysname, MyTable>.<column_name, sysname, MyColumn>';
GO
