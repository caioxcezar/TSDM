-- Enable Database for CDC
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
EXECUTE sys.sp_cdc_enable_db;
GO
