-- Create Scalar Function
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE OR ALTER FUNCTION <schema_name, sysname, dbo>.<function_name, sysname, MyFunction>
(
    @<parameter_name, sysname, value> <parameter_type, sysname, int>
)
RETURNS <return_type, sysname, int>
AS
BEGIN
    RETURN @<parameter_name, sysname, value>;
END;
GO
