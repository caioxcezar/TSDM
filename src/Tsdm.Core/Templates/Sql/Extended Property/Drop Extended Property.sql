-- Drop Extended Property
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
EXECUTE sys.sp_dropextendedproperty
    @name = N'<property_name, sysname, MS_Description>',
    @level0type = N'SCHEMA', @level0name = N'<schema_name, sysname, dbo>',
    @level1type = N'TABLE', @level1name = N'<table_name, sysname, MyTable>';
GO
