-- Create Database
-- Press Ctrl+Shift+M to fill in the template parameters.

USE master;
GO
IF DB_ID(N'<database_name, sysname, MyDatabase>') IS NOT NULL
    RAISERROR(N'Database <database_name, sysname, MyDatabase> already exists.', 16, 1);
ELSE
    CREATE DATABASE <database_name, sysname, MyDatabase>;
GO
