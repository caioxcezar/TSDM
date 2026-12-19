-- Create Multi-statement Table Function
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE OR ALTER FUNCTION <schema_name, sysname, dbo>.<function_name, sysname, MyFunction>
(
    @<parameter_name, sysname, value> <parameter_type, sysname, int>
)
RETURNS @result TABLE (<column_name, sysname, Value> <column_type, sysname, int>)
AS
BEGIN
    INSERT INTO @result VALUES (@<parameter_name, sysname, value>);
    RETURN;
END;
GO
