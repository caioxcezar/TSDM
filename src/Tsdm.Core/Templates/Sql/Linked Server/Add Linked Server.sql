-- Add Linked Server
-- Press Ctrl+Shift+M to fill in the template parameters.

USE master;
GO
EXECUTE sp_addlinkedserver
    @server = N'<linked_server_name, sysname, REMOTESERVER>',
    @srvproduct = N'',
    @provider = N'<provider_name, sysname, MSOLEDBSQL>',
    @datasrc = N'<data_source, nvarchar(4000), remote.example.com>';
GO
