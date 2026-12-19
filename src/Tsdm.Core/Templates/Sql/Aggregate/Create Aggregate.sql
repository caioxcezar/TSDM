-- Create Aggregate
-- Press Ctrl+Shift+M to fill in the template parameters.

CREATE AGGREGATE <schema_name, sysname, dbo>.<aggregate_name, sysname, MyAggregate>
    (@<input_name, sysname, value> <input_type, sysname, nvarchar(4000)>)
RETURNS <return_type, sysname, nvarchar(max)>
EXTERNAL NAME <assembly_name, sysname, MyAssembly>.<class_name, sysname, MyAggregate>;
GO
