-- Create CLR Type
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE TYPE <schema_name, sysname, dbo>.<type_name, sysname, Point>
EXTERNAL NAME <assembly_name, sysname, MyAssembly>.[<class_name, sysname, Point>];
GO
