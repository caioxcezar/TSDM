-- Restore Database with Move
-- Press Ctrl+Shift+M to fill in the template parameters.

USE master;
GO
RESTORE DATABASE <database_name, sysname, MyDatabase>
FROM DISK = N'<backup_file, nvarchar(260), /var/opt/mssql/backup/MyDatabase.bak>'
WITH MOVE N'<logical_data_name, sysname, MyDatabase>' TO N'<data_file, nvarchar(260), /var/opt/mssql/data/MyDatabase.mdf>',
    MOVE N'<logical_log_name, sysname, MyDatabase_log>' TO N'<log_file, nvarchar(260), /var/opt/mssql/data/MyDatabase_log.ldf>',
    RECOVERY, STATS = 10;
GO
