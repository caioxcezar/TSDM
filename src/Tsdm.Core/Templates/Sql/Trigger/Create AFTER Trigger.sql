-- Create AFTER Trigger
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE OR ALTER TRIGGER <schema_name, sysname, dbo>.<trigger_name, sysname, TR_MyTable_Audit>
ON <schema_name, sysname, dbo>.<table_name, sysname, MyTable>
AFTER <dml_events, , INSERT, UPDATE>
AS
BEGIN
    SET NOCOUNT ON;
    -- Read the changed rows from the inserted and deleted tables.
END;
GO
