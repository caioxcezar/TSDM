-- Create Server Trigger
-- Press Ctrl+Shift+M to fill in the template parameters.

USE master;
GO
CREATE OR ALTER TRIGGER <trigger_name, sysname, LogServerChanges>
ON ALL SERVER
FOR <event_type, , CREATE_DATABASE, DROP_DATABASE>
AS
BEGIN
    SET NOCOUNT ON;
    PRINT EVENTDATA().value('(/EVENT_INSTANCE/TSQLCommand/CommandText)[1]', 'nvarchar(max)');
END;
GO
