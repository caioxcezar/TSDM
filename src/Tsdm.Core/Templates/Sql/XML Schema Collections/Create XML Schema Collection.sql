-- Create XML Schema Collection
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE XML SCHEMA COLLECTION <schema_name, sysname, dbo>.<collection_name, sysname, MySchemaCollection>
AS N'<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema">
    <xsd:element name="item" type="xsd:string" />
</xsd:schema>';
GO
