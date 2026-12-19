-- Create Resource Pool
-- Press Ctrl+Shift+M to fill in the template parameters.

USE master;
GO
CREATE RESOURCE POOL <pool_name, sysname, ReportingPool>
WITH (MIN_CPU_PERCENT = <min_cpu_percent, int, 0>, MAX_CPU_PERCENT = <max_cpu_percent, int, 50>);
GO
ALTER RESOURCE GOVERNOR RECONFIGURE;
GO
