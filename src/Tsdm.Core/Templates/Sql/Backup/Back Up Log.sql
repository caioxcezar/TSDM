-- Back Up Log
-- Press Ctrl+Shift+M to fill in the template parameters.

BACKUP LOG <database_name, sysname, MyDatabase>
TO DISK = N'<backup_file, nvarchar(260), /var/opt/mssql/backup/MyDatabase.trn>'
WITH CHECKSUM, STATS = 10;
GO
