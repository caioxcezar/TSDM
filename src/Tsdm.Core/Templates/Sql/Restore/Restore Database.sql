-- Restore Database
-- Press Ctrl+Shift+M to fill in the template parameters.

USE master;
GO
RESTORE DATABASE <database_name, sysname, MyDatabase>
FROM DISK = N'<backup_file, nvarchar(260), /var/opt/mssql/backup/MyDatabase.bak>'
WITH <recovery_option, , RECOVERY>, STATS = 10;
GO
