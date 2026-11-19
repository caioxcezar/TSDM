-- D7 values, scoped to this session so a clean Compose server is sufficient.
CREATE TABLE #Types (i int,b bit,t tinyint,s smallint,l bigint,d decimal(38,10),m money,
sm smallmoney,f float,r real,dt date,tm time,dt2 datetime2,dto datetimeoffset,
legacy datetime,sd smalldatetime,g uniqueidentifier,c char(3),v varchar(10),nc nchar(3),
nv nvarchar(10),vm varchar(max),nm nvarchar(max),bin binary(3),vb varbinary(max),
x xml,sv sql_variant,h hierarchyid,gg geography,gm geometry);
INSERT #Types DEFAULT VALUES;
INSERT #Types VALUES(-2147483648,1,255,-32768,9223372036854775807,
9999999999999999999999999999.9999999999,-12.34,0.01,1E100,-1.25,'00010101',
'23:59:59.9999999','9999-12-31','2020-01-01T01:02:03+05:30','17530101','19000101',
'C0C9B04B-C0D6-4E12-AF33-22C13D38904A','a','',N'á',N'漢',REPLICATE(CAST('x' AS varchar(max)),9000),N'λ',0x0001,0x00ff,
'<r/>',CAST(42 AS int),hierarchyid::Parse('/1/'),geography::Point(1,2,4326),geometry::Point(1,2,0));
IF CAST(SERVERPROPERTY('ProductMajorVersion') AS int)>=17
BEGIN
    EXEC('ALTER TABLE #Types ADD j json, embedding vector(3)');
    EXEC('UPDATE #Types SET j=N''{"edge":true}'', embedding=''[0,-1,1]'' WHERE i IS NOT NULL');
END;
SELECT * FROM #Types ORDER BY i;
