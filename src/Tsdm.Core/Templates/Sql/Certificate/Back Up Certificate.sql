-- Back Up Certificate
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
BACKUP CERTIFICATE <certificate_name, sysname, MyCertificate>
TO FILE = '<certificate_file, nvarchar(260), /var/opt/mssql/backup/MyCertificate.cer>'
WITH PRIVATE KEY (
    FILE = '<private_key_file, nvarchar(260), /var/opt/mssql/backup/MyCertificate.pvk>',
    ENCRYPTION BY PASSWORD = '<password, sysname, ChangeThisPassword!1>');
GO
