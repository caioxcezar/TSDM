-- Create Azure SQL Database
-- Press Ctrl+Shift+M to fill in the template parameters.

-- Run this while connected to the logical server's master database.
CREATE DATABASE <database_name, sysname, MyDatabase>
(
    EDITION = '<edition, nvarchar(30), GeneralPurpose>',
    SERVICE_OBJECTIVE = '<service_objective, nvarchar(30), GP_S_Gen5_2>',
    MAXSIZE = <max_size_gb, int, 32> GB
);
GO
