-- Create Database Trigger
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE OR ALTER TRIGGER <trigger_name, sysname, LogSchemaChanges>
ON DATABASE
FOR <event_type, , DROP_TABLE, ALTER_TABLE>
AS
BEGIN
    SET NOCOUNT ON;
    PRINT EVENTDATA().value('(/EVENT_INSTANCE/TSQLCommand/CommandText)[1]', 'nvarchar(max)');
END;
GO
