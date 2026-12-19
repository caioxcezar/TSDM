-- Add Linked Server Login
-- Press Ctrl+Shift+M to fill in the template parameters.

USE master;
GO
EXECUTE sp_addlinkedsrvlogin
    @rmtsrvname = N'<linked_server_name, sysname, REMOTESERVER>',
    @useself = N'False',
    @locallogin = <local_login, sysname, NULL>,
    @rmtuser = N'<remote_user, sysname, remote_login>',
    @rmtpassword = N'<remote_password, sysname, ChangeThisPassword!1>';
GO
