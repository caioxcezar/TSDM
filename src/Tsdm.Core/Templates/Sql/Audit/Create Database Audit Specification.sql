-- Create Database Audit Specification
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE DATABASE AUDIT SPECIFICATION <specification_name, sysname, DatabaseAuditSpecification>
FOR SERVER AUDIT <audit_name, sysname, ServerAudit>
    ADD (SELECT, INSERT, UPDATE, DELETE ON SCHEMA::<schema_name, sysname, dbo> BY public)
WITH (STATE = ON);
GO
