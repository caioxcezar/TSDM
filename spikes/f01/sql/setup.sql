IF DB_ID('TsdmSpike') IS NULL CREATE DATABASE TsdmSpike;
GO
USE TsdmSpike;
GO
SET XACT_ABORT ON;
BEGIN TRAN;
IF OBJECT_ID('dbo.Mixed') IS NULL
BEGIN
 WITH digit(n) AS (SELECT n FROM (VALUES(0),(1),(2),(3),(4),(5),(6),(7),(8),(9)) d(n)),
 numbers(n) AS (SELECT 1+a.n+10*b.n+100*c.n+1000*d.n+10000*e.n+100000*f.n
 FROM digit a CROSS JOIN digit b CROSS JOIN digit c CROSS JOIN digit d CROSS JOIN digit e CROSS JOIN digit f)
 SELECT ISNULL(n,0) id, CAST(n%256 AS tinyint) bucket, CAST(n%32000 AS smallint) seq,
 CAST(n AS bigint) ordinal, CAST(n%2 AS bit) flag, CAST(n/10.0 AS decimal(38,10)) amount,
 CAST(n AS money) price, CAST(n AS real) x, CAST(n AS float) y,
 DATEADD(day,n%1000,CAST('20200101' AS date)) day_value, CAST('12:34' AS time) clock_value,
 CAST('20000101' AS datetime2) created, CAST('2000-01-01T01:00:00+03:00' AS datetimeoffset) stamp,
 NEWID() guid, CAST(n AS varchar(12)) label, CAST(N'á' AS nchar(2)) accent,
 CAST(n AS varbinary(4)) bytes, NULLIF(n%7,0) nullable,
 CAST('OK' AS char(2)) code, CAST(n AS nvarchar(12)) title INTO dbo.Mixed FROM numbers;
 ALTER TABLE dbo.Mixed ADD PRIMARY KEY(id);
END;
IF OBJECT_ID('dbo.Types') IS NULL
BEGIN
 CREATE TABLE dbo.Types (i int,b bit,t tinyint,s smallint,l bigint,d decimal(38,10),m money,
 sm smallmoney,f float,r real,dt date,tm time,dt2 datetime2,dto datetimeoffset,
 legacy datetime,sd smalldatetime,g uniqueidentifier,c char(3),v varchar(10),nc nchar(3),
 nv nvarchar(10),vm varchar(max),nm nvarchar(max),bin binary(3),vb varbinary(max),
 x xml,sv sql_variant,h hierarchyid,gg geography,gm geometry);
 INSERT dbo.Types DEFAULT VALUES;
 INSERT dbo.Types VALUES(-2147483648,1,255,-32768,9223372036854775807,
 9999999999999999999999999999.9999999999,-12.34,0.01,1E100,-1.25,'00010101',
 '23:59:59.9999999','9999-12-31','2020-01-01T01:02:03+05:30','17530101','19000101',
 NEWID(),'a','',N'á',N'漢',REPLICATE(CAST('x' AS varchar(max)),9000),N'λ',0x0001,0x00ff,
 '<r/>',CAST(42 AS int),hierarchyid::Parse('/1/'),geography::Point(1,2,4326),geometry::Point(1,2,0));
 IF CAST(SERVERPROPERTY('ProductMajorVersion') AS int)>=17
 BEGIN
 EXEC('ALTER TABLE dbo.Types ADD j json, embedding vector(3)');
 EXEC('UPDATE dbo.Types SET j=N''{"edge":true}'', embedding=''[0,-1,1]'' WHERE i IS NOT NULL');
 END;
END;
COMMIT;
GO
