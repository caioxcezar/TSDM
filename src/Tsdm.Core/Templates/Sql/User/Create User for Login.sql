-- Create User for Login
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE USER <user_name, sysname, MyUser> FOR LOGIN <login_name, sysname, MyLogin>
WITH DEFAULT_SCHEMA = <default_schema, sysname, dbo>;
GO
