-- Create Partition Function
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE PARTITION FUNCTION <function_name, sysname, PF_ByYear> (<input_type, sysname, date>)
AS RANGE RIGHT FOR VALUES (<boundary_values, , '20250101', '20260101'>);
GO
