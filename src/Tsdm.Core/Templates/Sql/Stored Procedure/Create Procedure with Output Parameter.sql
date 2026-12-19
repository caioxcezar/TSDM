-- Create Procedure with Output Parameter
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE OR ALTER PROCEDURE <schema_name, sysname, dbo>.<procedure_name, sysname, MyProcedure>
    @<input_name, sysname, Id> <input_type, sysname, int>,
    @<output_name, sysname, Total> <output_type, sysname, int> OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET @<output_name, sysname, Total> = @<input_name, sysname, Id>;
END;
GO
