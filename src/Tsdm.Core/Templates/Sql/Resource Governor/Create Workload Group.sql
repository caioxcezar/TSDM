-- Create Workload Group
-- Press Ctrl+Shift+M to fill in the template parameters.

USE master;
GO
CREATE WORKLOAD GROUP <group_name, sysname, ReportingGroup>
WITH (IMPORTANCE = <importance, , MEDIUM>)
USING <pool_name, sysname, ReportingPool>;
GO
ALTER RESOURCE GOVERNOR RECONFIGURE;
GO
