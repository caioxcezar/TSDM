-- Create Certificate
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE CERTIFICATE <certificate_name, sysname, MyCertificate>
    ENCRYPTION BY PASSWORD = '<password, sysname, ChangeThisPassword!1>'
    WITH SUBJECT = '<subject, nvarchar(128), Certificate subject>',
    EXPIRY_DATE = '<expiry_date, date, 20301231>';
GO
