-- Create Synonym
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE SYNONYM <schema_name, sysname, dbo>.<synonym_name, sysname, MySynonym>
FOR <target_database, sysname, OtherDatabase>.<target_schema, sysname, dbo>.<target_object, sysname, MyTable>;
GO
