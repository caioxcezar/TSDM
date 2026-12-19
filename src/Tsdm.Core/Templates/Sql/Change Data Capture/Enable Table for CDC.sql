-- Enable Table for CDC
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
EXECUTE sys.sp_cdc_enable_table
    @source_schema = N'<schema_name, sysname, dbo>',
    @source_name = N'<table_name, sysname, MyTable>',
    @role_name = <role_name, sysname, NULL>,
    @supports_net_changes = <supports_net_changes, bit, 0>;
GO
