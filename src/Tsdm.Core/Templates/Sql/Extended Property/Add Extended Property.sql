-- Add Extended Property
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
EXECUTE sys.sp_addextendedproperty
    @name = N'<property_name, sysname, MS_Description>',
    @value = N'<property_value, sql_variant, Describes the table.>',
    @level0type = N'SCHEMA', @level0name = N'<schema_name, sysname, dbo>',
    @level1type = N'TABLE', @level1name = N'<table_name, sysname, MyTable>';
GO
