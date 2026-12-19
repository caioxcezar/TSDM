-- Create Login with Password
-- Press Ctrl+Shift+M to fill in the template parameters.

USE master;
GO
CREATE LOGIN <login_name, sysname, MyLogin>
WITH PASSWORD = N'<password, sysname, ChangeThisPassword!1>' MUST_CHANGE,
    DEFAULT_DATABASE = <default_database, sysname, master>,
    CHECK_EXPIRATION = ON,
    CHECK_POLICY = ON;
GO
