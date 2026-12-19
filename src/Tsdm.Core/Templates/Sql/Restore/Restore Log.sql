-- Restore Log
-- Press Ctrl+Shift+M to fill in the template parameters.

USE master;
GO
RESTORE LOG <database_name, sysname, MyDatabase>
FROM DISK = N'<backup_file, nvarchar(260), /var/opt/mssql/backup/MyDatabase.trn>'
WITH <recovery_option, , NORECOVERY>;
GO
