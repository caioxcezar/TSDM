-- Create Server Audit
-- Press Ctrl+Shift+M to fill in the template parameters.

USE master;
GO
CREATE SERVER AUDIT <audit_name, sysname, ServerAudit>
TO FILE (FILEPATH = '<audit_folder, nvarchar(260), /var/opt/mssql/audit/>', MAXSIZE = <max_size_mb, int, 100> MB)
WITH (QUEUE_DELAY = 1000, ON_FAILURE = CONTINUE);
GO
ALTER SERVER AUDIT <audit_name, sysname, ServerAudit> WITH (STATE = ON);
GO
