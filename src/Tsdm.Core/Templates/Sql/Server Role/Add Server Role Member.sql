-- Add Server Role Member
-- Press Ctrl+Shift+M to fill in the template parameters.

USE master;
GO
ALTER SERVER ROLE <role_name, sysname, MyServerRole> ADD MEMBER <login_name, sysname, MyLogin>;
GO
