-- Detach Database
-- Press Ctrl+Shift+M to fill in the template parameters.

USE master;
GO
ALTER DATABASE <database_name, sysname, MyDatabase> SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
GO
EXECUTE sp_detach_db @dbname = N'<database_name, sysname, MyDatabase>';
GO
