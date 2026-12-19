-- Create Table
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE TABLE <schema_name, sysname, dbo>.<table_name, sysname, MyTable>
(
    <key_column, sysname, Id> <key_type, sysname, int> IDENTITY(1, 1) NOT NULL
        CONSTRAINT PK_<table_name, sysname, MyTable> PRIMARY KEY,
    <column_name, sysname, Name> <column_type, sysname, nvarchar(100)> NULL
);
GO
