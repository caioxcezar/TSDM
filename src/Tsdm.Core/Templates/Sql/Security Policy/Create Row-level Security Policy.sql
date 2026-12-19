-- Create Row-level Security Policy
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE OR ALTER FUNCTION <schema_name, sysname, dbo>.<predicate_name, sysname, fn_OwnerPredicate>(@owner sysname)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN SELECT 1 AS allowed WHERE @owner = USER_NAME();
GO
CREATE SECURITY POLICY <schema_name, sysname, dbo>.<policy_name, sysname, OwnerPolicy>
ADD FILTER PREDICATE <schema_name, sysname, dbo>.<predicate_name, sysname, fn_OwnerPredicate>(<owner_column, sysname, OwnerName>)
    ON <schema_name, sysname, dbo>.<table_name, sysname, MyTable>
WITH (STATE = ON);
GO
