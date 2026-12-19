-- Create Partition Scheme
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE PARTITION SCHEME <scheme_name, sysname, PS_ByYear>
AS PARTITION <function_name, sysname, PF_ByYear>
ALL TO (<filegroup_name, sysname, [PRIMARY]>);
GO
