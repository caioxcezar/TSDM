-- Attach Database
-- Press Ctrl+Shift+M to fill in the template parameters.

USE master;
GO
CREATE DATABASE <database_name, sysname, MyDatabase>
ON (FILENAME = N'<data_file, nvarchar(260), /var/opt/mssql/data/MyDatabase.mdf>'),
   (FILENAME = N'<log_file, nvarchar(260), /var/opt/mssql/data/MyDatabase_log.ldf>')
FOR ATTACH;
GO
