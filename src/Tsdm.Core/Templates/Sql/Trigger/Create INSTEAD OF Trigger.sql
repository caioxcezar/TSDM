-- Create INSTEAD OF Trigger
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE OR ALTER TRIGGER <schema_name, sysname, dbo>.<trigger_name, sysname, TR_MyView_Insert>
ON <schema_name, sysname, dbo>.<view_name, sysname, MyView>
INSTEAD OF INSERT
AS
BEGIN
    SET NOCOUNT ON;
    -- Write the rows from the inserted table to the base tables here.
END;
GO
