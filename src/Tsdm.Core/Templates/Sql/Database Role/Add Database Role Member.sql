-- Add Database Role Member
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
ALTER ROLE <role_name, sysname, MyRole> ADD MEMBER <user_name, sysname, MyUser>;
GO
