-- Back Up Database
-- Press Ctrl+Shift+M to fill in the template parameters.

BACKUP DATABASE <database_name, sysname, MyDatabase>
TO DISK = N'<backup_file, nvarchar(260), /var/opt/mssql/backup/MyDatabase.bak>'
WITH INIT, CHECKSUM, STATS = 10,
    NAME = N'<database_name, sysname, MyDatabase> full backup';
GO
