using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>R-09: XML/JSON hyperlink cells (RS-001 §5 Hyperlink cell).</summary>
public class CellLinkTests
{
    [Theory]
    [InlineData("xml", "<a b=\"1\" />", true, CellLinkKind.Xml)]
    [InlineData("xml", "plain text", false, CellLinkKind.Xml)]
    [InlineData("XML", "", true, CellLinkKind.Xml)]
    [InlineData("json", "{\"a\":1}", false, CellLinkKind.Json)]
    [InlineData("nvarchar", "{\"a\":1}", true, CellLinkKind.Json)]
    [InlineData("varchar", " [1, 2] ", true, CellLinkKind.Json)]
    [InlineData("ntext", "{}", true, CellLinkKind.Json)]
    [InlineData("nvarchar", "{\"a\":1}", false, CellLinkKind.None)]
    [InlineData("nvarchar", "42", true, CellLinkKind.None)]
    [InlineData("nvarchar", "\"text\"", true, CellLinkKind.None)]
    [InlineData("nvarchar", "{not json}", true, CellLinkKind.None)]
    [InlineData("nvarchar", "{\"a\":1} {\"b\":2}", true, CellLinkKind.None)]
    [InlineData("int", "[1]", true, CellLinkKind.None)]
    [InlineData("varbinary", "[1]", true, CellLinkKind.None)]
    public void RS001_10_XmlAlwaysLinks_JsonTextLinksPerOption(string type, string value, bool jsonOption, CellLinkKind expected) =>
        Assert.Equal(expected, CellLink.Kind(type, value, jsonOption));

    [Fact]
    public void RS001_10_NullNeverLinks()
    {
        Assert.Equal(CellLinkKind.None, CellLink.Kind("xml", null, true));
        Assert.Equal(CellLinkKind.None, CellLink.Kind("json", null, true));
    }

    [Fact]
    public void Format_IndentsXmlByTwoSpaces()
    {
        Assert.Equal("<profile>\n  <tier>gold</tier>\n  <tags>\n    <tag>a</tag>\n  </tags>\n</profile>",
            CellLink.Format(CellLinkKind.Xml, "<profile><tier>gold</tier><tags><tag>a</tag></tags></profile>"));
    }

    [Fact]
    public void Format_KeepsXmlFragmentsAndAttributes()
    {
        Assert.Equal("<a b=\"1\" />\n<c>t</c>", CellLink.Format(CellLinkKind.Xml, "<a b=\"1\" /><c>t</c>"));
    }

    [Fact]
    public void Format_IndentsJsonAndKeepsCharactersAndNumbers()
    {
        Assert.Equal("{\n  \"name\": \"Café\",\n  \"n\": 1.50,\n  \"tags\": [\n    \"a\"\n  ]\n}",
            CellLink.Format(CellLinkKind.Json, "{\"name\":\"Café\",\"n\":1.50,\"tags\":[\"a\"]}"));
    }

    [Theory]
    [InlineData(CellLinkKind.Xml, "<a><b></a>")]
    [InlineData(CellLinkKind.Json, "{\"a\":")]
    public void Format_ShowsValueAsItIsWhenItDoesNotParse(CellLinkKind kind, string value) =>
        Assert.Equal(value, CellLink.Format(kind, value));

    [Fact]
    public void Folds_XmlElementsAndCommentsSpanningLines()
    {
        var text = CellLink.Format(CellLinkKind.Xml, "<r><!--a\nb--><c><d /></c><e>x</e></r>");
        var folds = CellLink.Folds(CellLinkKind.Xml, text);
        Assert.Equal(["<r>", "<!--", "<c>"], folds.Select(fold => text[fold.Start..(fold.Start + Prefix(text, fold.Start))]));
        Assert.Equal(text.Length, folds[0].End);
        Assert.EndsWith("</c>", text[..folds[2].End], StringComparison.Ordinal);
        Assert.EndsWith("-->", text[..folds[1].End], StringComparison.Ordinal);

        static int Prefix(string text, int start) => text[start..].StartsWith("<!--", StringComparison.Ordinal) ? 4 : 3;
    }

    [Fact]
    public void Folds_JsonObjectsAndArraysSpanningLines_IgnoringBracesInStrings()
    {
        var text = CellLink.Format(CellLinkKind.Json, "{\"a\":[1,2],\"b\":\"{[\",\"c\":{}}");
        var folds = CellLink.Folds(CellLinkKind.Json, text);
        Assert.Equal([new FoldRange(0, text.Length), new FoldRange(text.IndexOf('[', StringComparison.Ordinal), text.IndexOf(']', StringComparison.Ordinal) + 1)], folds);
    }

    [Theory]
    [InlineData(CellLinkKind.Xml, "Profile", 1, "Profile1.xml")]
    [InlineData(CellLinkKind.Json, "Settings", 3, "Settings3.json")]
    [InlineData(CellLinkKind.Xml, "", 2, "XML2.xml")]
    [InlineData(CellLinkKind.Json, "", 4, "JSON4.json")]
    [InlineData(CellLinkKind.Xml, "a/b\\c", 1, "a_b_c1.xml")]
    [InlineData(CellLinkKind.ExecutionPlan, "Microsoft SQL Server 2005 XML Showplan", 1, "Microsoft SQL Server 2005 XML Showplan1.sqlplan")]
    [InlineData(CellLinkKind.ExecutionPlan, "", 2, "ExecutionPlan2.sqlplan")]
    public void Title_IsColumnNameNumberAndExtension(CellLinkKind kind, string column, int number, string expected) =>
        Assert.Equal(expected, CellLink.Title(kind, column, number));

    [Theory]
    [InlineData("xml", false)]
    [InlineData("nvarchar", false)]
    [InlineData("nvarchar", true)]
    public void P2001_7_ShowplanXmlInXmlOrTextColumnLinksAsExecutionPlan(string sqlType, bool jsonOption) =>
        Assert.Equal(CellLinkKind.ExecutionPlan, CellLink.Kind(sqlType, ExecutionPlanTests.JoinPlan, jsonOption));
}
