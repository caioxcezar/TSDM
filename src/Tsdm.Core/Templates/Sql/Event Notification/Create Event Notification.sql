-- Create Event Notification
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE EVENT NOTIFICATION <notification_name, sysname, NotifySchemaChanges>
ON DATABASE
FOR <event_type, , CREATE_TABLE, DROP_TABLE>
TO SERVICE '<service_name, nvarchar(256), NotifyService>', '<broker_instance, nvarchar(128), current database>';
GO
