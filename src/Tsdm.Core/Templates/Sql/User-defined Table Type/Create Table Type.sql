-- Create Table Type
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE TYPE <schema_name, sysname, dbo>.<type_name, sysname, IdList> AS TABLE
(
    <column_name, sysname, Id> <column_type, sysname, int> NOT NULL PRIMARY KEY
);
GO
