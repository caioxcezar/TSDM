-- Create Stored Procedure
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE OR ALTER PROCEDURE <schema_name, sysname, dbo>.<procedure_name, sysname, MyProcedure>
    @<parameter_name, sysname, Id> <parameter_type, sysname, int> = <parameter_default, , NULL>
AS
BEGIN
    SET NOCOUNT ON;
    SELECT @<parameter_name, sysname, Id> AS <parameter_name, sysname, Id>;
END;
GO
