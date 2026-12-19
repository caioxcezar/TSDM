-- Create Classifier Function
-- Press Ctrl+Shift+M to fill in the template parameters.

USE master;
GO
CREATE OR ALTER FUNCTION dbo.<function_name, sysname, ResourceClassifier>()
RETURNS sysname
WITH SCHEMABINDING
AS
BEGIN
    RETURN CASE WHEN APP_NAME() LIKE N'<application_pattern, nvarchar(128), Report%>'
        THEN N'<group_name, sysname, ReportingGroup>' ELSE N'default' END;
END;
GO
ALTER RESOURCE GOVERNOR WITH (CLASSIFIER_FUNCTION = dbo.<function_name, sysname, ResourceClassifier>);
ALTER RESOURCE GOVERNOR RECONFIGURE;
GO
