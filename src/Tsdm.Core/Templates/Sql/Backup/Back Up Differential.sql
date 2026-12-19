-- Back Up Differential
-- Press Ctrl+Shift+M to fill in the template parameters.

BACKUP DATABASE <database_name, sysname, MyDatabase>
TO DISK = N'<backup_file, nvarchar(260), /var/opt/mssql/backup/MyDatabase_diff.bak>'
WITH DIFFERENTIAL, CHECKSUM, STATS = 10;
GO
