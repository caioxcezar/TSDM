-- Create Credential
-- Press Ctrl+Shift+M to fill in the template parameters.

USE master;
GO
CREATE CREDENTIAL <credential_name, sysname, MyCredential>
WITH IDENTITY = '<identity_name, nvarchar(4000), domain_user>',
    SECRET = '<secret, nvarchar(4000), ChangeThisSecret!1>';
GO
