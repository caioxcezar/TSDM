-- Create Contained User
-- Press Ctrl+Shift+M to fill in the template parameters.

-- Requires a contained database.
USE <database_name, sysname, MyDatabase>;
GO
CREATE USER <user_name, sysname, MyUser>
WITH PASSWORD = N'<password, sysname, ChangeThisPassword!1>',
    DEFAULT_SCHEMA = <default_schema, sysname, dbo>;
GO
