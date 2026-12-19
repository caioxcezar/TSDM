-- Create Server Audit Specification
-- Press Ctrl+Shift+M to fill in the template parameters.

USE master;
GO
CREATE SERVER AUDIT SPECIFICATION <specification_name, sysname, ServerAuditSpecification>
FOR SERVER AUDIT <audit_name, sysname, ServerAudit>
    ADD (FAILED_LOGIN_GROUP),
    ADD (SUCCESSFUL_LOGIN_GROUP)
WITH (STATE = ON);
GO
