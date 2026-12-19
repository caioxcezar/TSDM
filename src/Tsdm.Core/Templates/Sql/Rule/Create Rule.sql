-- Create Rule
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE RULE <schema_name, sysname, dbo>.<rule_name, sysname, PositiveRule>
AS @value <condition, , BETWEEN 0 AND 100>;
GO
