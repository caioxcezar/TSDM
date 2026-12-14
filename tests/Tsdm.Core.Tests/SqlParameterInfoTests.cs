using System.Collections.ObjectModel;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class SqlParameterInfoTests
{
    private static SqlParameterInfo? At(string sql, int? engineMajorVersion = null) =>
        SqlCompletionEngine.GetParameterInfo(sql, sql.Length, CreateSnapshot(), engineMajorVersion: engineMajorVersion);

    private static string Bold(SqlParameterInfo info, int signature = -1)
    {
        var segments = info.Signatures[signature < 0 ? info.SelectedSignature : signature].Format(info.ArgumentIndex);
        return string.Concat(segments.Select(s => s.IsCurrent ? $"**{s.Text}**" : s.Text));
    }

    [Fact]
    public void QE004_06_DateAddOpenParen_ShowsSignatureWithFirstParameterBold()
    {
        var info = At("SELECT DATEADD(");

        Assert.NotNull(info);
        Assert.Equal(0, info.ArgumentIndex);
        Assert.Equal("DATEADD(**datepart**, number bigint, date) RETURNS type of date, or datetime when date is a string literal", Bold(info));
        Assert.Equal("SELECT ".Length, info.CallStart);
    }

    [Fact]
    public void QE004_06_DateAddComma_MovesBoldToSecondParameter()
    {
        var info = At("SELECT dateadd(day,");

        Assert.NotNull(info);
        Assert.Equal(1, info.ArgumentIndex);
        Assert.Equal("DATEADD(datepart, **number bigint**, date) RETURNS type of date, or datetime when date is a string literal", Bold(info));
        Assert.Equal("DATEADD(datepart, number bigint, date) RETURNS type of date, or datetime when date is a string literal", info.Signatures[0].ToString());
    }

    [Fact]
    public void NestedFunction_ShowsInnerCall_ThenRevertsToOuterWhenComplete()
    {
        var inner = At("SELECT DATEADD(day, LEN(");
        Assert.Equal("LEN(**string_expression varchar**) RETURNS int, or bigint when string_expression is (max)", Bold(inner!));

        var outer = At("SELECT DATEADD(day, LEN(@s), ");
        Assert.Equal("DATEADD(datepart, number bigint, **date**) RETURNS type of date, or datetime when date is a string literal", Bold(outer!));
    }

    [Fact]
    public void ClosingParenthesis_ClosesParameterInfo()
    {
        Assert.Null(At("SELECT DATEADD(day, 1, GETDATE())"));
        Assert.Null(At("SELECT DATEADD(day, 1, GETDATE());"));
    }

    [Fact]
    public void StringOrCommentArgument_KeepsTheCall()
    {
        Assert.Equal(1, At("SELECT CHARINDEX('a', 'ab")!.ArgumentIndex);
        Assert.Equal(1, At("SELECT CHARINDEX('a', /* x")!.ArgumentIndex);
        Assert.Equal(0, At("SELECT LEN('a,(b")!.ArgumentIndex);
    }

    [Fact]
    public void GroupingParentheses_AreTransparent()
    {
        var info = At("SELECT DATEADD(day, (1 + 2) * (");

        Assert.Equal(1, info!.ArgumentIndex);
    }

    [Fact]
    public void Overloads_SelectFirstThatAcceptsTheArgument()
    {
        var info = At("SELECT CHARINDEX('a', @s, ");

        Assert.Equal(2, info!.Signatures.Count);
        Assert.Equal(1, info.SelectedSignature);
        Assert.Equal("CHARINDEX(expressionToFind, expressionToSearch, **start_location bigint**) RETURNS int, or bigint when expressionToSearch is (max)", Bold(info));
    }

    [Theory]
    [InlineData("SELECT CHARINDEX('a', CAST('abc' AS varchar(max))", "int, or bigint when expressionToSearch is (max)")]
    [InlineData("SELECT PATINDEX('%a%', ", "int, or bigint when expression is (max)")]
    [InlineData("SELECT ISNULL(CAST(NULL AS int), ", "type of check_expression")]
    [InlineData("SELECT NULLIF(1, ", "type of the first expression")]
    [InlineData("SELECT COALESCE(1, ", "highest-precedence type of the expressions")]
    [InlineData("SELECT IIF(1 = 1, ", "highest-precedence type of true_value and false_value")]
    [InlineData("SELECT MAX(", "type of expression")]
    [InlineData("SELECT LAG(", "type of scalar_expression")]
    [InlineData("SELECT LEN(CAST('abc' AS varchar(max))", "int, or bigint when string_expression is (max)")]
    [InlineData("SELECT DATALENGTH(CAST('abc' AS varchar(max))", "int, or bigint when expression is (max)")]
    [InlineData("SELECT DATE_BUCKET(day, 1, CAST('20250101' AS date)", "type of date", 16)]
    [InlineData("SELECT DATETRUNC(day, CAST('20250101' AS date)", "type of date, or datetime2(7) when date is a string literal", 16)]
    [InlineData("SELECT DATETRUNC(day, '20250101'", "type of date, or datetime2(7) when date is a string literal", 16)]
    [InlineData("SELECT CEILING(CAST(1 AS smallint)", "int for tinyint, smallint or int; otherwise depends on the type of numeric_expression")]
    [InlineData("SELECT CEILING(CAST(1 AS tinyint)", "int for tinyint, smallint or int; otherwise depends on the type of numeric_expression")]
    [InlineData("SELECT FLOOR(CAST(1 AS smallint)", "int for tinyint, smallint or int; otherwise depends on the type of numeric_expression")]
    [InlineData("SELECT FLOOR(CAST(1 AS tinyint)", "int for tinyint, smallint or int; otherwise depends on the type of numeric_expression")]
    [InlineData("SELECT ABS(CAST(1 AS int)", "int for tinyint, smallint or int; otherwise depends on the type of numeric_expression")]
    [InlineData("SELECT SIGN(CAST(1 AS tinyint)", "int for tinyint, smallint or int; otherwise depends on the type of numeric_expression")]
    [InlineData("SELECT DEGREES(CAST(1 AS smallint)", "int for tinyint, smallint or int; otherwise depends on the type of numeric_expression")]
    [InlineData("SELECT RADIANS(CAST(1 AS tinyint)", "int for tinyint, smallint or int; otherwise depends on the type of numeric_expression")]
    [InlineData("SELECT DATEADD(day, 1, SYSDATETIME()", "type of date, or datetime when date is a string literal")]
    [InlineData("SELECT DATEADD(day, 1, '20250101'", "type of date, or datetime when date is a string literal")]
    [InlineData("SELECT ROUND(1.5, ", "depends on the type of numeric_expression")]
    [InlineData("SELECT SUM(", "depends on the type of expression")]
    [InlineData("SELECT LEFT(N'abc', ", "varchar, or nvarchar when character_expression is Unicode")]
    [InlineData("SELECT REPLACE(N'abc', ", "varchar, or nvarchar when any argument is Unicode")]
    [InlineData("SELECT SUBSTRING(0x0102, ", "depends on the type of expression")]
    [InlineData("SELECT CONCAT(1, ", "depends on the types of the arguments")]
    public void InputDependentReturnType_StatesTheRule(string sql, string returns, int? engineMajorVersion = null)
    {
        var info = At(sql, engineMajorVersion);

        Assert.NotNull(info);
        Assert.All(info.Signatures, signature => Assert.Equal(returns, signature.Returns));
    }

    [Theory]
    [InlineData("ISNUMERIC", "int")]
    [InlineData("ISDATE", "int")]
    [InlineData("COUNT", "int")]
    [InlineData("COUNT_BIG", "bigint")]
    [InlineData("DATEDIFF", "int")]
    [InlineData("ISJSON", "bit")]
    public void FixedReturnType_IsTheDocumentedSqlType(string name, string returns) =>
        Assert.All(SqlBuiltInSignatures.Find(name, null), signature => Assert.Equal(returns, signature.Returns));

    [Fact]
    public void ShippedSignatures_KeepReturnProseInResources()
    {
        using var stream = typeof(SqlBuiltInSignatures).Assembly
            .GetManifestResourceStream("Tsdm.Core.SqlVocabulary.function-signatures.json")!;
        using var table = System.Text.Json.JsonDocument.Parse(stream);
        var rules = 0;
        foreach (var function in table.RootElement.GetProperty("functions").EnumerateObject())
        {
            foreach (var overload in function.Value.EnumerateArray())
            {
                if (overload.TryGetProperty("parameterRules", out var parameterRules))
                {
                    var parameters = overload.GetProperty("parameters").EnumerateArray().Select(p => p.GetString()).ToList();
                    foreach (var parameterRule in parameterRules.EnumerateObject())
                    {
                        Assert.Contains(parameterRule.Name, parameters);
                        var ruleName = parameterRule.Value.GetProperty("rule").GetString();
                        Assert.False(string.IsNullOrEmpty(Localizer.CoreStrings.GetString(
                            SqlBuiltInSignatures.ParameterRuleResourcePrefix + ruleName,
                            System.Globalization.CultureInfo.InvariantCulture)), $"{function.Name}: {ruleName}");
                    }
                }
                if (overload.TryGetProperty("returnsRule", out var rule))
                {
                    // Explanatory prose comes from Core resources; the table holds only SQL tokens.
                    Assert.False(overload.TryGetProperty("returns", out _), function.Name);
                    var format = Localizer.CoreStrings.GetString(
                        SqlBuiltInSignatures.ReturnsRuleResourcePrefix + rule.GetString(),
                        System.Globalization.CultureInfo.InvariantCulture);
                    Assert.False(string.IsNullOrEmpty(format), $"{function.Name}: {rule.GetString()}");
                    rules++;
                }
                else
                {
                    var returns = overload.GetProperty("returns").GetString()!;
                    Assert.Matches(@"^[A-Za-z_0-9]+(\((max|\d+(, \d+)?)\))?$", returns);
                }
            }
        }
        Assert.True(rules > 0);
        Assert.All(SqlBuiltInSignatures.Names, name =>
            Assert.All(SqlBuiltInSignatures.Find(name, null), signature => Assert.False(string.IsNullOrEmpty(signature.Returns))));
    }

    [Fact]
    public void ShippedSignatures_UseSqlVariantOnlyForFunctionsThatReturnIt()
    {
        var variantReturns = SqlBuiltInSignatures.Names
            .Where(name => SqlBuiltInSignatures.Find(name, null)
                .Any(signature => string.Equals(signature.Returns, "sql_variant", StringComparison.OrdinalIgnoreCase)))
            .ToList();

        Assert.Equal(["SERVERPROPERTY"], variantReturns);
    }

    [Fact]
    public void VariadicFunction_KeepsLastParameterBold()
    {
        var info = At("SELECT CONCAT(@a, @b, @c, ");

        Assert.Equal("CONCAT(string_value1, **string_value2 [, ...]**) RETURNS depends on the types of the arguments", Bold(info!));
    }

    [Theory]
    [InlineData(14, "number int")]
    [InlineData(15, "number int")]
    [InlineData(16, "number int")]
    [InlineData(17, "number bigint")]
    [InlineData(null, "number bigint")]
    public void DateAddNumber_AcceptsBigintFromSqlServer2025(int? engineMajorVersion, string number)
    {
        var info = At("SELECT DATEADD(second, ", engineMajorVersion);

        Assert.NotNull(info);
        Assert.Single(info.Signatures);
        Assert.Equal(
            $"DATEADD(datepart, **{number}**, date) RETURNS type of date, or datetime when date is a string literal",
            Bold(info));
    }

    [Theory]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(null)]
    public void DateTruncAndDateBucket_StateTheAcceptedDateTypes(int? engineMajorVersion)
    {
        var truncate = At("SELECT DATETRUNC(day, '20250101'", engineMajorVersion);
        Assert.Equal(
            "DATETRUNC(datepart, **date (any date or time type, or a string literal)**) RETURNS type of date, or datetime2(7) when date is a string literal",
            Bold(truncate!));

        var bucket = At("SELECT DATE_BUCKET(day, 1, CAST('20250101' AS date), ", engineMajorVersion);
        Assert.Equal(2, bucket!.Signatures.Count);
        Assert.Equal(
            "DATE_BUCKET(datepart, number int, date (any date or time type)) RETURNS type of date",
            bucket.Signatures[0].ToString());
        Assert.Equal(
            "DATE_BUCKET(datepart, number int, date (any date or time type), **origin (same type as date)**) RETURNS type of date",
            Bold(bucket));
    }

    [Fact]
    public void BuiltInOverloadsRespectEngineVersion()
    {
        Assert.Single(At("SELECT LTRIM(", engineMajorVersion: 14)!.Signatures);
        Assert.Equal(2, At("SELECT LTRIM(", engineMajorVersion: 16)!.Signatures.Count);
    }

    [Fact]
    public void IsJsonTypeConstraintOverload_RequiresSqlServer2022()
    {
        Assert.Single(At("SELECT ISJSON(", engineMajorVersion: 14)!.Signatures);
        Assert.Single(At("SELECT ISJSON(", engineMajorVersion: 15)!.Signatures);
        var info = At("SELECT ISJSON(@j, ", engineMajorVersion: 16)!;
        Assert.Equal(2, info.Signatures.Count);
        Assert.Equal("ISJSON(expression nvarchar(max), **json_type_constraint**) RETURNS bit", Bold(info));
    }

    [Theory]
    [InlineData("DATETRUNC", "SELECT DATETRUNC(")]
    [InlineData("DATE_BUCKET", "SELECT DATE_BUCKET(")]
    [InlineData("GREATEST", "SELECT GREATEST(")]
    [InlineData("LEAST", "SELECT LEAST(")]
    public void FunctionsIntroducedInSqlServer2022_AreHiddenOnOlderEngines(string name, string sql)
    {
        Assert.Equal(16, SqlBuiltInSignatures.IntroducedIn(name));
        Assert.Null(At(sql, engineMajorVersion: 14));
        Assert.Null(At(sql, engineMajorVersion: 15));
        Assert.Equal(name, At(sql, engineMajorVersion: 16)!.Signatures[0].Name);
        Assert.Equal(name, At(sql)!.Signatures[0].Name);
    }

    [Fact]
    public void ShippedSignatures_IntroducedAfterOldestEngine_AreHiddenBeforeTheirVocabularyVersion()
    {
        foreach (var name in SqlBuiltInSignatures.Names)
        {
            if (SqlBuiltInSignatures.IntroducedIn(name) is not { } introduced)
                continue;
            Assert.Empty(SqlBuiltInSignatures.Find(name, introduced - 1));
            Assert.NotEmpty(SqlBuiltInSignatures.Find(name, introduced));
        }
    }

    [Fact]
    public void CatalogFunction_ShowsParametersAndReturnType()
    {
        var info = At("SELECT dbo.fnTotal(");

        Assert.Equal("dbo.fnTotal(**@OrderId int**) RETURNS decimal(10, 2)", Bold(info!));
        Assert.Equal("SELECT ".Length, info!.CallStart);
    }

    [Fact]
    public void QE004_12_ExecProcedureFollowedBySpace_ShowsProcedureParameters()
    {
        var info = At("EXEC dbo.uspGetBillOfMaterials ");

        Assert.NotNull(info);
        Assert.Equal("dbo.uspGetBillOfMaterials **@StartProductID int**, @CheckDate datetime", Bold(info));
        Assert.True(info.Signatures[0].IsProcedure);
    }

    [Fact]
    public void ExecWithoutSpace_DoesNotOpen()
    {
        Assert.Null(At("EXEC dbo.uspGetBillOfMaterials"));
    }

    [Fact]
    public void ExecComma_MovesToNextParameter_AndNamedArgumentSelectsItsParameter()
    {
        Assert.Equal(
            "dbo.uspGetBillOfMaterials @StartProductID int, **@CheckDate datetime**",
            Bold(At("EXEC @rc = dbo.uspGetBillOfMaterials 1, ")!));
        Assert.Equal(
            "dbo.uspGetBillOfMaterials @StartProductID int, **@CheckDate datetime**",
            Bold(At("EXECUTE dbo.uspGetBillOfMaterials @CheckDate = ")!));
        Assert.Equal(
            "dbo.uspGetOrders @CustomerId int, **@Total money OUTPUT**",
            Bold(At("EXEC dbo.uspGetOrders 1, @t ")!));
    }

    [Fact]
    public void ProcedureCreatedEarlierInScript_ShowsItsParameters()
    {
        var info = At("CREATE PROCEDURE dbo.uspNew @A int, @B varchar(10) AS SELECT 1\nGO\nEXEC dbo.uspNew 1, ");

        Assert.Equal("dbo.uspNew @A int, **@B varchar(10)**", Bold(info!));
    }

    [Fact]
    public void FunctionCreatedEarlierInScript_ShowsItsParametersAndReturnType()
    {
        var scalar = At("CREATE FUNCTION dbo.fnNew(@n int) RETURNS int AS BEGIN RETURN @n; END\nGO\nSELECT dbo.fnNew(");
        Assert.Equal("dbo.fnNew(**@n int**) RETURNS int", Bold(scalar!));

        var inline = At("CREATE OR ALTER FUNCTION dbo.fnRows(@a int, @b varchar(10)) RETURNS TABLE AS RETURN SELECT @a AS a\n" +
            "GO\nSELECT * FROM dbo.fnRows(1, ");
        Assert.Equal("dbo.fnRows(@a int, **@b varchar(10)**) RETURNS TABLE", Bold(inline!));

        var multi = At("CREATE FUNCTION dbo.fnMulti(@a int) RETURNS @t TABLE (x int) AS BEGIN RETURN; END\n" +
            "GO\nSELECT * FROM dbo.fnMulti(");
        Assert.Equal("dbo.fnMulti(**@a int**) RETURNS TABLE", Bold(multi!));
    }

    [Fact]
    public void TableValuedCalls_AfterFromJoinOrApply_ShowTheirSignature()
    {
        Assert.Equal(
            "STRING_SPLIT(**string nvarchar(max)**, separator nvarchar(1)) RETURNS TABLE",
            Bold(At("SELECT * FROM STRING_SPLIT(", engineMajorVersion: 14)!));
        Assert.Equal("dbo.fnOrders(**@CustomerId int**) RETURNS TABLE", Bold(At("SELECT * FROM dbo.fnOrders(")!));
        Assert.Equal(
            "dbo.fnOrders(**@CustomerId int**) RETURNS TABLE",
            Bold(At("SELECT * FROM dbo.Customers c CROSS APPLY dbo.fnOrders(")!));
        Assert.Equal(
            "dbo.fnOrders(**@CustomerId int**) RETURNS TABLE",
            Bold(At("SELECT * FROM dbo.Customers c INNER JOIN dbo.fnOrders(")!));
        Assert.Equal("SELECT * FROM ".Length, At("SELECT * FROM dbo.fnOrders(")!.CallStart);
    }

    [Fact]
    public void TableSourceParenthesis_ThatIsNotATableValuedCall_ShowsNothing()
    {
        // Table hints and scalar functions are not table-valued calls.
        Assert.Null(At("SELECT * FROM dbo.Customers ("));
        Assert.Null(At("SELECT * FROM dbo.fnTotal("));
        Assert.Null(At("SELECT * FROM LEN("));
        Assert.Null(At("SELECT * FROM dbo.Customers c CROSS APPLY dbo.Customers("));
    }

    [Theory]
    [InlineData("SELECT * FROM dbo.T, LEN (")]
    [InlineData("SELECT * FROM dbo.T AS t, LEN(")]
    [InlineData("SELECT * FROM dbo.T (NOLOCK), LEN (")]
    [InlineData("SELECT * FROM dbo.T WITH (NOLOCK), LEN (")]
    [InlineData("SELECT * FROM dbo.T FOR SYSTEM_TIME ALL, LEN (")]
    [InlineData("SELECT * FROM dbo.A JOIN dbo.B ON dbo.A.Id = dbo.B.Id, LEN (")]
    [InlineData("SELECT * FROM dbo.A a JOIN dbo.B b ON CASE WHEN a.id = b.id THEN 1 ELSE 0 END = 1, LEN (")]
    [InlineData("SELECT * FROM dbo.A a JOIN dbo.B b ON CASE WHEN a.id = b.id THEN CASE WHEN a.x = 1 THEN 1 ELSE 0 END ELSE 0 END = 1, LEN (")]
    [InlineData("SELECT * FROM dbo.T, dbo.fnTotal(")]
    [InlineData("UPDATE dbo.T SET a = 1 FROM dbo.T, LEN (")]
    public void FromClauseComma_TableHintOrScalarFunction_ShowsNothing(string sql) => Assert.Null(At(sql));

    [Theory]
    [InlineData("SELECT * FROM dbo.T, STRING_SPLIT(", "STRING_SPLIT")]
    [InlineData("SELECT * FROM dbo.T WITH (NOLOCK), STRING_SPLIT(", "STRING_SPLIT")]
    [InlineData("SELECT * FROM dbo.T, dbo.fnOrders(", "dbo.fnOrders")]
    [InlineData("SELECT * FROM dbo.A a JOIN dbo.B b ON CASE WHEN a.id = b.id THEN 1 ELSE 0 END = 1, STRING_SPLIT(", "STRING_SPLIT")]
    [InlineData("SELECT * FROM dbo.A a JOIN dbo.B b ON CASE WHEN a.id = b.id THEN 1 ELSE 0 END = 1, dbo.fnOrders(", "dbo.fnOrders")]
    public void FromClauseComma_TableValuedFunction_ShowsItsSignature(string sql, string name) =>
        Assert.Equal(name, At(sql)!.Signatures[0].Name);

    [Theory]
    [InlineData("SELECT a, LEN(", "LEN")]
    [InlineData("SELECT CASE WHEN a = 1 THEN 1 ELSE 0 END, LEN(", "LEN")]
    [InlineData("SELECT * FROM dbo.T WHERE x IN (1, LEN(", "LEN")]
    [InlineData("SELECT * FROM dbo.T GROUP BY a, LEN(", "LEN")]
    [InlineData("SELECT * FROM dbo.T GROUP BY CASE WHEN a = 1 THEN 1 ELSE 0 END, LEN(", "LEN")]
    [InlineData("SELECT * FROM dbo.T ORDER BY a, LEN(", "LEN")]
    [InlineData("UPDATE dbo.T SET a = 1, b = LEN(", "LEN")]
    [InlineData("SELECT * FROM dbo.A JOIN dbo.B ON a.x = COALESCE(1, LEN(", "LEN")]
    public void NonFromClauseComma_StillOpensScalarCalls(string sql, string name) =>
        Assert.Equal(name, At(sql)!.Signatures[0].Name);

    [Fact]
    public void JoinAndMergePredicates_ShowScalarCalls()
    {
        Assert.Equal(
            "LEN(**string_expression varchar**) RETURNS int, or bigint when string_expression is (max)",
            Bold(At("SELECT * FROM dbo.Customers a JOIN dbo.Customers b ON LEN(")!));
        Assert.NotNull(At("SELECT * FROM dbo.Customers a JOIN dbo.Customers b ON a.CustomerID = LEN("));
        Assert.NotNull(At("SELECT * FROM dbo.Customers a LEFT JOIN (SELECT 1 AS x) b ON LEN("));
        Assert.NotNull(At("MERGE dbo.Customers t USING dbo.Customers s ON LEN("));
    }

    [Fact]
    public void ColumnListsAfterOn_ShowNothing()
    {
        Assert.Null(At("CREATE INDEX ix ON LEN ("));
        Assert.Null(At("CREATE TABLE t (a int) ON LEN ("));
        Assert.Null(At("CREATE STATISTICS s ON LEN ("));
        Assert.Null(At("GRANT SELECT ON LEN ("));
    }

    [Fact]
    public void InsertColumnList_WithOrWithoutInto_ShowsNothing()
    {
        Assert.Null(At("INSERT INTO LEN ("));
        Assert.Null(At("INSERT LEN ("));
        Assert.Null(At("INSERT dbo.Customers ("));
    }

    [Theory]
    [InlineData("WITH LEN(")]
    [InlineData("WITH LEN (n, ")]
    [InlineData(";WITH c AS (SELECT 1 AS n), LEN(")]
    [InlineData("WITH c (n) AS (SELECT LEN('a')), d AS (SELECT (1) AS m), LEN(")]
    [InlineData("WITH c AS (SELECT 1 AS n), [fnTotal] (")]
    [InlineData("WITH c AS (SELECT 1 AS n), dbo.fnTotal(")]
    public void CommonTableExpressionColumnList_ShowsNothing(string sql) => Assert.Null(At(sql));

    [Theory]
    [InlineData("WITH c AS (SELECT LEN(", "LEN")]
    [InlineData("WITH c (n) AS (SELECT 1) SELECT n, LEN(", "LEN")]
    [InlineData("SELECT CAST(1 AS int), LEN(", "LEN")]
    [InlineData("SELECT a FROM t WITH (NOLOCK) WHERE x IN (1, LEN(", "LEN")]
    public void CallsAroundCommonTableExpressions_StillShowTheSignature(string sql, string name) =>
        Assert.Equal(name, At(sql)!.Signatures[0].Name);

    [Fact]
    public void ProceduresOnly_ResolvesExecWithoutLookingAtFunctionCalls()
    {
        static SqlParameterInfo? ProceduresOnly(string sql) =>
            SqlCompletionEngine.GetParameterInfo(sql, sql.Length, CreateSnapshot(), proceduresOnly: true);

        Assert.Equal(
            "dbo.uspGetBillOfMaterials **@StartProductID int**, @CheckDate datetime",
            Bold(ProceduresOnly("EXEC dbo.uspGetBillOfMaterials ")!));
        Assert.Null(ProceduresOnly("SELECT DATEADD(day, "));
        Assert.Null(ProceduresOnly("SELECT "));
    }

    [Theory]
    [InlineData("EXEC p ")]
    [InlineData("exec dbo.p ")]
    [InlineData("EXECUTE Sample..p\t")]
    [InlineData("EXEC [Sample].[dbo].[my proc] ")]
    [InlineData("EXEC \"dbo\" . \"p\" ")]
    [InlineData("EXEC @rc = dbo.p ")]
    [InlineData("EXEC\n  dbo.p\n ")]
    [InlineData("EXEC /* c */ dbo.p ")]
    [InlineData("EXEC -- c\n dbo.p ")]
    [InlineData("EXEC dbo.\"p\"\"q\" ")]
    [InlineData("EXEC \"\"\"p\" ")]
    [InlineData("EXEC dbo.[p[q] ")]
    [InlineData("EXEC [p[q] ")]
    [InlineData("EXEC [a]]b[c] ")]
    [InlineData("EXEC [s[t].[p[q] ")]
    [InlineData("SELECT '[' EXEC [p] ")]
    [InlineData("EXEC dbo /* schema */ .p ")]
    [InlineData("EXEC [dbo]/* schema */.[p] ")]
    [InlineData("EXEC Sample /* db */ . /* schema */ .p ")]
    [InlineData("EXEC dbo -- schema\n .p ")]
    public void MayFollowExecProcedureName_AcceptsEveryProcedureNameForm(string sql) =>
        Assert.True(SqlCompletionEngine.MayFollowExecProcedureName(offset => sql[offset], sql.Length));

    [Theory]
    [InlineData("SELECT ")]
    [InlineData("SELECT a ")]
    [InlineData("SELECT a.b ")]
    [InlineData("SET @x = a ")]
    [InlineData("WHERE a = b ")]
    [InlineData("EXEC p 1 ")]
    [InlineData("EXEC p, ")]
    [InlineData("EXEC p")]
    [InlineData(" ")]
    [InlineData("SELECT [p[q] ")]
    [InlineData("SELECT \"p\"\"q\" ")]
    [InlineData("EXEC p [q] ")]
    [InlineData("SELECT a\n.b ")]
    public void MayFollowExecProcedureName_RejectsOtherSpaces(string sql) =>
        Assert.False(SqlCompletionEngine.MayFollowExecProcedureName(offset => sql[offset], sql.Length));

    [Fact]
    public void ProceduresOnly_SpaceAfterSelectInALargeBatch_ReadsOnlyTheTextNearTheCaret()
    {
        static string Batch(int lines) =>
            string.Concat(Enumerable.Repeat("SELECT CustomerId FROM dbo.Customers WHERE CustomerId = 1;\n", lines)) + "SELECT ";
        static int Reads(string batch)
        {
            var reads = 0;
            Assert.False(SqlCompletionEngine.MayFollowExecProcedureName(offset => { reads++; return batch[offset]; }, batch.Length));
            return reads;
        }

        var large = Batch(15_000);
        Assert.True(large.Length > 800_000);
        // Only the text before the caret and at most the previous line (a comment after EXEC) are read.
        Assert.Equal(Reads(Batch(2)), Reads(large));
        Assert.True(Reads(large) < 200);
        Assert.Null(SqlCompletionEngine.GetParameterInfo(large, large.Length, CreateSnapshot(), proceduresOnly: true));
    }

    [Theory]
    [InlineData("EXEC dbo /* schema */ .uspGetBillOfMaterials ")]
    [InlineData("EXEC dbo -- schema\n.uspGetBillOfMaterials ")]
    [InlineData("EXEC dbo /* a */ . /* b */ uspGetBillOfMaterials ")]
    public void ProceduresOnly_CommentBetweenNameParts_ResolvesTheProcedure(string sql)
    {
        Assert.True(SqlCompletionEngine.MayFollowExecProcedureName(offset => sql[offset], sql.Length));
        var info = SqlCompletionEngine.GetParameterInfo(sql, sql.Length, CreateSnapshot(), proceduresOnly: true);

        Assert.NotNull(info);
        Assert.Equal("dbo.uspGetBillOfMaterials **@StartProductID int**, @CheckDate datetime", Bold(info));
    }

    [Theory]
    [InlineData("EXEC Sales..uspGetBillOfMaterials ")]
    [InlineData("EXEC Sales. .uspGetBillOfMaterials ")]
    [InlineData("EXEC [Sales]..[uspGetBillOfMaterials] ")]
    public void ExecWithOmittedSchema_ResolvesTheProcedure(string sql)
    {
        var info = At(sql);

        Assert.NotNull(info);
        Assert.Equal("Sales.dbo.uspGetBillOfMaterials **@StartProductID int**, @CheckDate datetime", Bold(info));
    }

    [Theory]
    [InlineData("EXEC dbo.\"p\"\"q\" ", "dbo.p\"q @Quote int")]
    [InlineData("EXEC dbo.[p[q] ", "dbo.p[q @Bracket int")]
    public void ProceduresOnly_DelimitedNameWithEscapedOrEmbeddedDelimiters_ResolvesTheProcedure(string sql, string expected)
    {
        var snapshot = CreateSnapshot(extraProcedures: [
            new(33, 1, "dbo", "p\"q", IntelliSenseObjectKind.StoredProcedure),
            new(34, 1, "dbo", "p[q", IntelliSenseObjectKind.StoredProcedure)]);

        Assert.True(SqlCompletionEngine.MayFollowExecProcedureName(offset => sql[offset], sql.Length));
        var info = SqlCompletionEngine.GetParameterInfo(sql, sql.Length, snapshot, proceduresOnly: true);

        Assert.NotNull(info);
        Assert.Equal(expected, info.Signatures[0].ToString());
    }

    [Theory]
    [InlineData(null, "dbo.p @Dbo int")]
    [InlineData("dbo", "dbo.p @Dbo int")]
    [InlineData("other", "other.p @Other int")]
    [InlineData("sales", "dbo.p @Dbo int")]
    public void ExecUnqualifiedName_UsesSqlServerSchemaOrder(string? defaultSchema, string expected)
    {
        // other.p is listed first; SQL Server looks in sys, the caller's default schema, then dbo.
        var snapshot = CreateSnapshot(defaultSchema, [
            new(30, 2, "other", "p", IntelliSenseObjectKind.StoredProcedure),
            new(31, 1, "dbo", "p", IntelliSenseObjectKind.StoredProcedure)]);

        var info = SqlCompletionEngine.GetParameterInfo("EXEC p ", 7, snapshot, proceduresOnly: true);

        Assert.NotNull(info);
        Assert.Equal(expected, info.Signatures[0].ToString());
        Assert.Equal(expected, SqlCompletionEngine.GetParameterInfo("EXEC p 1, ", 10, snapshot)!.Signatures[0].ToString());
    }

    [Fact]
    public void ExecUnqualifiedName_PrefersTheSysSchema()
    {
        var snapshot = CreateSnapshot("other", [
            new(30, 2, "other", "p", IntelliSenseObjectKind.StoredProcedure),
            new(32, 3, "sys", "p", IntelliSenseObjectKind.StoredProcedure, IsSystem: true)]);

        Assert.Equal("sys.p @Sys int", SqlCompletionEngine.GetParameterInfo("EXEC p ", 7, snapshot)!.Signatures[0].ToString());
    }

    [Fact]
    public void ExecUnqualifiedName_OnlyInAnotherSchema_ShowsNothingWhenTheDefaultSchemaIsKnown()
    {
        var snapshot = CreateSnapshot("dbo", [new(30, 2, "other", "p", IntelliSenseObjectKind.StoredProcedure)]);

        Assert.Null(SqlCompletionEngine.GetParameterInfo("EXEC p ", 7, snapshot));
        Assert.NotNull(SqlCompletionEngine.GetParameterInfo("EXEC other.p ", 13, snapshot));
    }

    [Fact]
    public void ProceduresOnly_SpaceAfterAnArgument_DoesNotOpen()
    {
        static SqlParameterInfo? ProceduresOnly(string sql) =>
            SqlCompletionEngine.GetParameterInfo(sql, sql.Length, CreateSnapshot(), proceduresOnly: true);

        Assert.NotNull(ProceduresOnly("EXEC @rc = dbo.uspGetBillOfMaterials "));
        Assert.Null(ProceduresOnly("EXEC dbo.uspGetBillOfMaterials 1 "));
        Assert.Null(ProceduresOnly("EXEC dbo.uspGetBillOfMaterials 1, "));
        Assert.Null(ProceduresOnly("EXEC dbo.uspGetBillOfMaterials @CheckDate = "));
        // Ctrl+Shift+Space and a typed comma still resolve inside the argument list.
        Assert.NotNull(At("EXEC dbo.uspGetBillOfMaterials 1 "));
    }

    [Fact]
    public void ProceduresOnly_SpaceInsideACommentAfterTheName_DoesNotOpen()
    {
        static SqlParameterInfo? ProceduresOnly(string sql) =>
            SqlCompletionEngine.GetParameterInfo(sql, sql.Length, CreateSnapshot(), proceduresOnly: true);

        Assert.NotNull(ProceduresOnly("EXEC dbo.uspGetBillOfMaterials \t "));
        Assert.Null(ProceduresOnly("EXEC dbo.uspGetBillOfMaterials -- "));
        Assert.Null(ProceduresOnly("EXEC dbo.uspGetBillOfMaterials -- comment "));
        Assert.Null(ProceduresOnly("EXEC dbo.uspGetBillOfMaterials /* comment */ "));
        // An open tooltip still follows the caret through a comment inside the call.
        Assert.NotNull(At("EXEC dbo.uspGetBillOfMaterials -- comment "));
    }

    [Fact]
    public void CaretMovingThroughTheSameCall_ParsesTheScriptOnce()
    {
        var snapshot = CreateSnapshot();
        var script = "CREATE PROCEDURE dbo.uspDemo @Id int, @Name varchar(10) AS SELECT 1\nGO\n" +
            "EXEC dbo.uspDemo 12345, 'abc'";
        SqlParameterInfo? Resolve(string text, int caret) => SqlCompletionEngine.GetParameterInfo(text, caret, snapshot);

        foreach (var caret in new[] { script.Length - 1, script.Length - 4, script.IndexOf("234", StringComparison.Ordinal), script.Length })
            Assert.Equal("dbo.uspDemo @Id int, @Name varchar(10)", Resolve(script, caret)!.Signatures[0].ToString());
        Assert.Equal(1, snapshot.ScriptScanCount);

        // Typing in the arguments keeps the text before the call, so the scan is reused.
        var typed = script + ", 1";
        Assert.Equal(2, Resolve(typed, typed.Length)!.ArgumentIndex);
        Assert.Equal(1, snapshot.ScriptScanCount);

        // An edit before the call parses the script again.
        var edited = "-- x\n" + script;
        Assert.NotNull(Resolve(edited, edited.Length));
        Assert.Equal(2, snapshot.ScriptScanCount);
    }

    [Fact]
    public void TryRefreshParameterInfo_TracksArgumentsAndNestedCallsWithoutFullScript()
    {
        var snapshot = CreateSnapshot();
        var prefix = string.Concat(Enumerable.Repeat("SELECT 1;\n", 90_000));
        var openedSql = prefix + "SELECT DATEADD(day, 1, ";
        var current = SqlCompletionEngine.GetParameterInfo(openedSql, openedSql.Length, snapshot)!;
        Assert.Equal(2, current.ArgumentIndex);
        Assert.Equal(prefix.Length + "SELECT ".Length, current.CallStart);

        static string NeverReadFullScript() => throw new InvalidOperationException("Full script should not be read.");

        // Typing spaces in the open call stays on the bounded fast path.
        var withSpaces = "DATEADD(day, 1, " + new string(' ', 25);
        Assert.True(SqlCompletionEngine.TryRefreshParameterInfo(
            current, withSpaces, current.CallStart + withSpaces.Length, snapshot, out var refreshed, NeverReadFullScript));
        Assert.Equal(2, refreshed!.ArgumentIndex);
        Assert.Equal(current.CallStart, refreshed.CallStart);

        // Entering a nested built-in call resolves from the call slice without reading the full script.
        var nestedCall = withSpaces + "LEN('a'";
        Assert.True(SqlCompletionEngine.TryRefreshParameterInfo(
            refreshed, nestedCall, current.CallStart + nestedCall.Length, snapshot, out var nested, NeverReadFullScript));
        Assert.Equal("LEN", nested!.Signatures[0].Name);
        Assert.Equal(0, nested.ArgumentIndex);

        // Closing the nested call asks the caller to pop back to the outer call.
        var closedNested = "LEN('a')";
        Assert.False(SqlCompletionEngine.TryRefreshParameterInfo(
            nested, closedNested, nested.CallStart + closedNested.Length, snapshot, out _, NeverReadFullScript));

        // Refreshing the outer call after the nested call closed returns to DATEADD without reading the full script.
        var backToOuter = nestedCall + ")";
        Assert.True(SqlCompletionEngine.TryRefreshParameterInfo(
            current, backToOuter, current.CallStart + backToOuter.Length, snapshot, out var outer, NeverReadFullScript));
        Assert.Equal("DATEADD", outer!.Signatures[0].Name);
        Assert.Equal(2, outer.ArgumentIndex);

        // Closing the outer call, a semicolon, or a batch separator exits the fast path.
        Assert.False(SqlCompletionEngine.TryRefreshParameterInfo(
            current, backToOuter + ")", current.CallStart + backToOuter.Length + 1, snapshot, out _, NeverReadFullScript));
        Assert.False(SqlCompletionEngine.TryRefreshParameterInfo(
            current, withSpaces + ";", current.CallStart + withSpaces.Length + 1, snapshot, out _, NeverReadFullScript));
        Assert.False(SqlCompletionEngine.TryRefreshParameterInfo(
            current, withSpaces + "\nGO\n", current.CallStart + withSpaces.Length + 4, snapshot, out _, NeverReadFullScript));
    }

    [Fact]
    public void TryRefreshParameterInfo_ExecProcedure_TracksPositionalAndNamedArguments()
    {
        var snapshot = CreateSnapshot();
        var sql = "EXEC dbo.uspGetBillOfMaterials ";
        var current = SqlCompletionEngine.GetParameterInfo(sql, sql.Length, snapshot)!;
        static string NeverReadFullScript() => throw new InvalidOperationException("Full script should not be read.");

        var secondArg = "dbo.uspGetBillOfMaterials 1, ";
        Assert.True(SqlCompletionEngine.TryRefreshParameterInfo(
            current, secondArg, current.CallStart + secondArg.Length, snapshot, out var refreshed, NeverReadFullScript));
        Assert.Equal(1, refreshed!.ArgumentIndex);

        var namedArg = "dbo.uspGetBillOfMaterials @CheckDate = '2026-01-01'";
        Assert.True(SqlCompletionEngine.TryRefreshParameterInfo(
            current, namedArg, current.CallStart + namedArg.Length, snapshot, out var named, NeverReadFullScript));
        Assert.Equal(1, named!.ArgumentIndex);

        var ended = "dbo.uspGetBillOfMaterials 1\nSELECT ";
        Assert.False(SqlCompletionEngine.TryRefreshParameterInfo(
            current, ended, current.CallStart + ended.Length, snapshot, out _, NeverReadFullScript));
    }

    [Fact]
    public void ExtendedStoredProcedure_IsNotSupported()
    {
        Assert.Null(At("EXEC dbo.xp_custom "));
    }

    [Fact]
    public void ExecEndsAtNextStatement()
    {
        Assert.Null(At("EXEC dbo.uspGetOrders 1; SELECT "));
        Assert.Null(At("EXEC dbo.uspGetOrders 1\nSELECT "));
    }

    [Theory]
    [InlineData("WAITFOR DELAY '00:00:01'")]
    [InlineData("THROW 50000, 'x', ")]
    [InlineData("RAISERROR ('x', 16, ")]
    [InlineData("BREAK ")]
    [InlineData("GOTO done ")]
    [InlineData("FETCH NEXT FROM c ")]
    [InlineData("DBCC CHECKDB ")]
    [InlineData("ENABLE TRIGGER ALL ON dbo.t")]
    [InlineData("DISABLE TRIGGER ALL ON dbo.t")]
    public void ExecEndsAtNextStatement_WithoutSemicolon(string nextStatement)
    {
        Assert.Null(At("EXEC dbo.uspGetBillOfMaterials 1, '2026-01-01'\n" + nextStatement));
    }

    [Theory]
    [InlineData("EXEC dbo.Send ", "dbo.Send")]
    [InlineData("EXEC Send ", "dbo.Send")]
    [InlineData("EXECUTE dbo.Receive ", "dbo.Receive")]
    [InlineData("EXEC Receive ", "dbo.Receive")]
    [InlineData("EXEC dbo.Enable ", "dbo.Enable")]
    [InlineData("EXEC Enable ", "dbo.Enable")]
    [InlineData("EXEC @rc = Disable ", "dbo.Disable")]
    [InlineData("GO\nEXEC dbo.Disable ", "dbo.Disable")]
    public void ExecProcedureNamedLikeAStatementKeyword_ShowsItsParameters(string sql, string name)
    {
        var info = At(sql);

        Assert.NotNull(info);
        Assert.Equal($"{name} **@Id int**", Bold(info));
        Assert.True(info.Signatures[0].IsProcedure);
    }

    [Theory]
    [InlineData("EXEC dbo.uspGetBillOfMaterials 1, enable")]
    [InlineData("EXEC dbo.uspGetBillOfMaterials 1, send")]
    public void ExecArgumentSpelledLikeAStatementKeyword_KeepsTheCall(string sql)
    {
        var info = At(sql);

        Assert.NotNull(info);
        Assert.Equal(1, info.ArgumentIndex);
    }

    [Fact]
    public void NonCalls_ShowNothing()
    {
        Assert.Null(At("SELECT * FROM dbo.Customers WHERE CustomerId IN ("));
        Assert.Null(At("INSERT INTO dbo.Customers ("));
        Assert.Null(At("CREATE TABLE LEN ("));
        Assert.Null(At("SELECT 'DATEADD("));
        Assert.Null(At("SELECT 1 -- DATEADD("));
        Assert.Null(At("SELECT dbo.Unknown("));
    }

    [Fact]
    public void InsideFunctionBody_ShowsNothing()
    {
        Assert.Null(At("CREATE FUNCTION dbo.f() RETURNS int AS BEGIN RETURN DATEADD("));
    }

    [Fact]
    public void ShippedSignaturesHaveUniqueUpperCaseNames()
    {
        var names = SqlBuiltInSignatures.Names.ToList();
        Assert.Contains("DATEADD", names);
        Assert.All(names, name => Assert.Equal(name.ToUpperInvariant(), name));
        Assert.All(names, name => Assert.NotEmpty(SqlBuiltInSignatures.Find(name, null)));
    }

    private static IntelliSenseCatalogSnapshot CreateSnapshot(
        string? defaultSchema = null,
        IReadOnlyList<IntelliSenseObject>? extraProcedures = null)
    {
        var objects = new List<IntelliSenseObject>
        {
            new(10, 1, "dbo", "Customers", IntelliSenseObjectKind.UserTable),
            new(14, 1, "dbo", "uspGetOrders", IntelliSenseObjectKind.StoredProcedure),
            new(15, 1, "dbo", "fnTotal", IntelliSenseObjectKind.ScalarFunction),
            new(17, 1, "dbo", "uspGetBillOfMaterials", IntelliSenseObjectKind.StoredProcedure),
            new(18, 1, "dbo", "xp_custom", IntelliSenseObjectKind.ExtendedStoredProcedure),
            new(19, 1, "dbo", "fnOrders", IntelliSenseObjectKind.InlineTableValuedFunction),
            new(20, 1, "dbo", "Send", IntelliSenseObjectKind.StoredProcedure),
            new(21, 1, "dbo", "Receive", IntelliSenseObjectKind.StoredProcedure),
            new(22, 1, "dbo", "Enable", IntelliSenseObjectKind.StoredProcedure),
            new(23, 1, "dbo", "Disable", IntelliSenseObjectKind.StoredProcedure)
        };
        var columns = new Dictionary<int, IReadOnlyList<IntelliSenseColumn>>
        {
            [10] = [new IntelliSenseColumn(10, 1, "CustomerId", 56, "int", 4, 10, 0, false)]
        };
        var parameters = new Dictionary<int, IReadOnlyList<IntelliSenseParameter>>
        {
            [14] =
            [
                new IntelliSenseParameter(14, 1, "@CustomerId", 56, "int", 4, 10, 0, false),
                new IntelliSenseParameter(14, 2, "@Total", 60, "money", 8, 19, 4, true)
            ],
            [15] =
            [
                new IntelliSenseParameter(15, 0, "", 106, "decimal", 9, 10, 2, false),
                new IntelliSenseParameter(15, 1, "@OrderId", 56, "int", 4, 10, 0, false)
            ],
            [17] =
            [
                new IntelliSenseParameter(17, 1, "@StartProductID", 56, "int", 4, 10, 0, false),
                new IntelliSenseParameter(17, 2, "@CheckDate", 61, "datetime", 8, 23, 3, false)
            ],
            [18] = [new IntelliSenseParameter(18, 1, "@a", 56, "int", 4, 10, 0, false)],
            [19] = [new IntelliSenseParameter(19, 1, "@CustomerId", 56, "int", 4, 10, 0, false)],
            [20] = [new IntelliSenseParameter(20, 1, "@Id", 56, "int", 4, 10, 0, false)],
            [21] = [new IntelliSenseParameter(21, 1, "@Id", 56, "int", 4, 10, 0, false)],
            [22] = [new IntelliSenseParameter(22, 1, "@Id", 56, "int", 4, 10, 0, false)],
            [23] = [new IntelliSenseParameter(23, 1, "@Id", 56, "int", 4, 10, 0, false)],
            [30] = [new IntelliSenseParameter(30, 1, "@Other", 56, "int", 4, 10, 0, false)],
            [31] = [new IntelliSenseParameter(31, 1, "@Dbo", 56, "int", 4, 10, 0, false)],
            [32] = [new IntelliSenseParameter(32, 1, "@Sys", 56, "int", 4, 10, 0, false)],
            [33] = [new IntelliSenseParameter(33, 1, "@Quote", 56, "int", 4, 10, 0, false)],
            [34] = [new IntelliSenseParameter(34, 1, "@Bracket", 56, "int", 4, 10, 0, false)]
        };
        // Extra procedures come first, so a lookup that takes the first match shows the wrong one.
        objects.InsertRange(0, extraProcedures ?? []);
        var db = new IntelliSenseDatabaseMetadata(
            "Sales",
            [new IntelliSenseSchema(1, "dbo")],
            objects,
            new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseColumn>>(columns),
            new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseParameter>>(parameters),
            [],
            defaultSchema);

        return new IntelliSenseCatalogSnapshot(
            ["master", "Sales"],
            "Sales",
            new ReadOnlyDictionary<string, IntelliSenseDatabaseMetadata>(
                new Dictionary<string, IntelliSenseDatabaseMetadata>(StringComparer.OrdinalIgnoreCase) { ["Sales"] = db }),
            isLoading: false,
            lastError: null,
            version: 1);
    }
}
