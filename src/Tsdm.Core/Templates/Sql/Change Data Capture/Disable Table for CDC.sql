-- Disable Table for CDC
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
EXECUTE sys.sp_cdc_disable_table
    @source_schema = N'<schema_name, sysname, dbo>',
    @source_name = N'<table_name, sysname, MyTable>',
    @capture_instance = N'all';
GO
