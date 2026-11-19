using Microsoft.Data.SqlClient;
using Microsoft.SqlServer.Management.Common;
using Microsoft.SqlServer.Management.Smo;
using System.Data;
using System.Text.Json;

var options=new SqlConnectionStringBuilder { DataSource="sql2022",UserID="sa",Password=Console.ReadLine(),Pooling=false };
using var sql=new SqlConnection(options.ConnectionString);
sql.Open();
void Exec(string text){using var cmd=new SqlCommand(text,sql);cmd.ExecuteNonQuery();}
string Snapshot(){
    using var cmd=new SqlCommand("""
        SELECT c.name col,TYPE_NAME(c.user_type_id) type,c.is_nullable,i.name idx,i.is_unique,i.is_primary_key,
          ic.key_ordinal,ic.is_descending_key,f.name fk,OBJECT_NAME(f.referenced_object_id) parent
        FROM sys.columns c
        LEFT JOIN sys.index_columns ic ON ic.object_id=c.object_id AND ic.column_id=c.column_id
        LEFT JOIN sys.indexes i ON i.object_id=ic.object_id AND i.index_id=ic.index_id
        LEFT JOIN sys.foreign_key_columns fc ON fc.parent_object_id=c.object_id AND fc.parent_column_id=c.column_id
        LEFT JOIN sys.foreign_keys f ON f.object_id=fc.constraint_object_id
        WHERE c.object_id=OBJECT_ID('dbo.Child') ORDER BY c.column_id,i.name FOR JSON PATH
        """,sql);
    return (string)cmd.ExecuteScalar();
}
var db="TsdmSmo"+Guid.NewGuid().ToString("N");
Exec("CREATE DATABASE "+db);
try{
    sql.ChangeDatabase(db);
    Exec("CREATE TABLE dbo.Parent(id int NOT NULL PRIMARY KEY); CREATE TABLE dbo.Child(id int NOT NULL CONSTRAINT PK_Child PRIMARY KEY, parent_id int NULL CONSTRAINT FK_Child REFERENCES dbo.Parent(id)); CREATE INDEX IX_Child ON dbo.Child(parent_id DESC)");
    var expected=Snapshot();
    var server=new Server(new ServerConnection(sql));
    var table=server.Databases[db].Tables["Child","dbo"];
    var ddl=table.Script(new ScriptingOptions{DriAll=true,Indexes=true,SchemaQualify=true}).Cast<string>().ToList();
    Exec("DROP TABLE dbo.Child");
    foreach(var batch in ddl){Console.WriteLine(batch);Exec(batch);}
    var actual=Snapshot();
    Console.WriteLine(actual);
    if(expected!=actual)throw new Exception("Catalog mismatch after replay");
}finally{
    sql.ChangeDatabase("master");
    Exec("ALTER DATABASE "+db+" SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE "+db);
}
