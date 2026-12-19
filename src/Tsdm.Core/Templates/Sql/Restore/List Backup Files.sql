-- List Backup Files
-- Press Ctrl+Shift+M to fill in the template parameters.

RESTORE FILELISTONLY
FROM DISK = N'<backup_file, nvarchar(260), /var/opt/mssql/backup/MyDatabase.bak>';
GO
