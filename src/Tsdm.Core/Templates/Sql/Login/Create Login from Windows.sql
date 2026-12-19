-- Create Login from Windows
-- Press Ctrl+Shift+M to fill in the template parameters.

USE master;
GO
CREATE LOGIN [<domain_name, sysname, DOMAIN>\<user_name, sysname, user>] FROM WINDOWS
WITH DEFAULT_DATABASE = <default_database, sysname, master>;
GO
