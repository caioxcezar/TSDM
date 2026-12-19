-- Create Inline Table Function
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE OR ALTER FUNCTION <schema_name, sysname, dbo>.<function_name, sysname, MyFunction>
(
    @<parameter_name, sysname, value> <parameter_type, sysname, int>
)
RETURNS TABLE
AS
RETURN
(
    SELECT @<parameter_name, sysname, value> AS <column_name, sysname, Value>
);
GO
