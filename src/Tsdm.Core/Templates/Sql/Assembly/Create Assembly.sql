-- Create Assembly
-- Press Ctrl+Shift+M to fill in the template parameters.

CREATE ASSEMBLY <assembly_name, sysname, MyAssembly>
AUTHORIZATION <owner_name, sysname, dbo>
FROM '<assembly_path, nvarchar(260), /var/opt/mssql/assemblies/MyAssembly.dll>'
WITH PERMISSION_SET = <permission_set, , SAFE>;
GO
