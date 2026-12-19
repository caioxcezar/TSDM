-- Create Server Role
-- Press Ctrl+Shift+M to fill in the template parameters.

USE master;
GO
CREATE SERVER ROLE <role_name, sysname, MyServerRole> AUTHORIZATION <owner_name, sysname, sa>;
GO
