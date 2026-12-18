using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public sealed class TemplateParametersTests
{
    private const string Template = """
        -- Create <Database_Name, sysname, Database_Name>
        CREATE DATABASE <Database_Name, sysname, Database_Name>
            ON (NAME = N'<Database_Name, sysname, Database_Name>_data',
                FILENAME = N'<data_path, nvarchar(4000), /var/opt/mssql/data/>');
        GO
        CREATE TRIGGER t ON DATABASE FOR <Event_Type, , DROP_TABLE, ALTER_TABLE> AS SELECT 1;
        UPDATE t SET <Column Name, sysname,> = <Value,,> WHERE a < b;
        """;

    [Fact]
    public void P2003_3_ListsEachPlaceholderOnceInOrderOfFirstAppearanceWithTypeAndDefault()
    {
        var parameters = TemplateParameters.Find(Template);

        Assert.Equal(
            [
                new TemplateParameter("Database_Name", "sysname", "Database_Name"),
                new TemplateParameter("data_path", "nvarchar(4000)", "/var/opt/mssql/data/"),
                new TemplateParameter("Event_Type", "", "DROP_TABLE, ALTER_TABLE"),
                new TemplateParameter("Column Name", "sysname", ""),
                new TemplateParameter("Value", "", ""),
            ],
            parameters);
    }

    [Fact]
    public void P2003_3_ReplaceSubstitutesEveryOccurrenceIncludingStringsAndComments()
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Database_Name"] = "Sales",
            ["data_path"] = "/srv/data/",
            ["Event_Type"] = "CREATE_TABLE",
            ["Column Name"] = "Amount",
            ["Value"] = "0",
        };

        var result = TemplateParameters.Replace(Template, values);

        Assert.Equal("""
            -- Create Sales
            CREATE DATABASE Sales
                ON (NAME = N'Sales_data',
                    FILENAME = N'/srv/data/');
            GO
            CREATE TRIGGER t ON DATABASE FOR CREATE_TABLE AS SELECT 1;
            UPDATE t SET Amount = 0 WHERE a < b;
            """, result);
        Assert.Empty(TemplateParameters.Find(result));
    }

    [Fact]
    public void P2003_3_SharedNameUsesFirstTypeAndDefaultAndReplacesEveryToken()
    {
        const string text = "<p, int, 1> <p, sysname, other> <q, , x>";

        var parameter = Assert.Single(TemplateParameters.Find(text), p => p.Name == "p");
        Assert.Equal(new TemplateParameter("p", "int", "1"), parameter);
        Assert.Equal("9 9 <q, , x>",
            TemplateParameters.Replace(text, new Dictionary<string, string> { ["p"] = "9" }));
    }

    [Fact]
    public void P2003_3_EditsAreOrderedAndCoverExactTokenSpans()
    {
        const string text = "SELECT <a,int,1>, <b,int,2>;";

        var edits = TemplateParameters.GetReplacements(text,
            new Dictionary<string, string> { ["a"] = "10", ["b"] = "20" });

        Assert.Equal([new TextEdit(7, 9, "10"), new TextEdit(18, 9, "20")], edits);
    }

    [Theory]
    [InlineData("SELECT 1 WHERE a < b AND c > d;")]
    [InlineData("SELECT '<a, b>';")]
    [InlineData("<name, type\n, default>")]
    [InlineData("< , int, 1>")]
    [InlineData("")]
    public void P2003_7_TextWithoutCompleteTokensHasNoParameters(string text)
    {
        Assert.Empty(TemplateParameters.Find(text));
        Assert.Equal(text, TemplateParameters.Replace(text, new Dictionary<string, string> { ["name"] = "x" }));
    }

    [Fact]
    public void P2003_ResolveDefaultsUsesEachTokensOwnDefault()
    {
        Assert.Equal("1 other x", TemplateParameters.ResolveDefaults("<p, int, 1> <p, sysname, other> <q, , x>"));
    }
}
