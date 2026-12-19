-- Create Alias Type
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE TYPE <schema_name, sysname, dbo>.<type_name, sysname, PhoneNumber>
FROM <base_type, sysname, varchar(20)> <nullability, , NULL>;
GO
