-- Enable Change Tracking on Database
-- Press Ctrl+Shift+M to fill in the template parameters.

ALTER DATABASE <database_name, sysname, MyDatabase>
SET CHANGE_TRACKING = ON
    (CHANGE_RETENTION = <retention_days, int, 2> DAYS, AUTO_CLEANUP = ON);
GO
