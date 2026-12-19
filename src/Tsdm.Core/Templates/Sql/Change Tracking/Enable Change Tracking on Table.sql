-- Enable Change Tracking on Table
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
ALTER TABLE <schema_name, sysname, dbo>.<table_name, sysname, MyTable>
ENABLE CHANGE_TRACKING
WITH (TRACK_COLUMNS_UPDATED = <track_columns_updated, , OFF>);
GO
