using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class TableDesignerColumnPropertiesTests
{
    private static readonly Func<string, string> Localize = key => key switch
    {
        "TableDesignerCategoryGeneral" => "(General)",
        "TableDesignerCategoryTableDesigner" => "Table Designer",
        "TableDesignerYes" => "Yes",
        "TableDesignerNo" => "No",
        "TableDesignerCollationDatabaseDefault" => "<database default>",
        _ => key
    };

    private static TableDesignerModel ModelWith(params (string Name, string Type)[] columns)
    {
        var model = new TableDesignerModel("srv01", "Sales", "Customers");
        for (var i = 0; i < columns.Length; i++)
        {
            Assert.True(model.CommitColumnName(i, columns[i].Name).Succeeded);
            Assert.True(model.CommitDataType(i, columns[i].Type).Succeeded);
        }

        return model;
    }

    private static PropertyGridEntry Get(IReadOnlyList<PropertyGridEntry> entries, string id) =>
        Assert.Single(entries, entry => entry.Id == id);

    [Fact]
    public void DLG008_4_SelectedRowPropertiesHaveGeneralAndTableDesignerCategories()
    {
        var model = ModelWith(("Name", "nvarchar(50)"));

        var entries = TableDesignerColumnProperties.Build(model, model.Rows[0], Localize);

        Assert.Equal(new[] { "(General)", "Table Designer" },
            entries.Select(entry => entry.Category.Label).Distinct().Order(StringComparer.Ordinal));
        Assert.All(new[] { "Name", "AllowNulls", "DataType", "DefaultValue", "Length", "Precision", "Scale" },
            id => Assert.Equal(TableDesignerColumnProperties.GeneralCategoryId, Get(entries, id).Category.Id));
        Assert.All(new[] { "Collation", "ComputedColumnSpecification", "CondensedDataType", "Description", "IdentitySpecification", "IsSparse", "RowGuid" },
            id => Assert.Equal(TableDesignerColumnProperties.TableDesignerCategoryId, Get(entries, id).Category.Id));

        Assert.Equal("Name", Get(entries, "Name").Value);
        Assert.Equal("Yes", Get(entries, "AllowNulls").Value);
        Assert.Equal("nvarchar", Get(entries, "DataType").Value);
        Assert.Equal("50", Get(entries, "Length").Value);
        Assert.Equal("nvarchar(50)", Get(entries, "CondensedDataType").Value);
        Assert.Equal("<database default>", Get(entries, "Collation").Value);
        Assert.Equal("100", Get(entries, "Size").Value);
        Assert.Equal("No", Get(entries, "IdentitySpecification").Value);
        Assert.Equal("IdentitySpecification", Get(entries, "IsIdentity").ParentId);
        Assert.Equal("ComputedColumnSpecification", Get(entries, "Formula").ParentId);
        Assert.Equal(PropertyEditorKind.Text, Get(entries, "Length").Editor);
        Assert.Equal(PropertyEditorKind.ReadOnly, Get(entries, "Precision").Editor);
        Assert.Equal(PropertyEditorKind.ReadOnly, Get(entries, "IsIdentity").Editor);
        Assert.Equal(PropertyEditorKind.ReadOnly, Get(entries, "RowGuid").Editor);
        Assert.Equal(PropertyEditorKind.ReadOnly, Get(entries, "IsReplicated").Editor);
        Assert.Equal("TableDesignerPropertyLengthDescription", Get(entries, "Length").Description);
    }

    [Fact]
    public void DLG008_4_EmptyNewColumnRowShowsNoProperties()
    {
        var model = new TableDesignerModel("srv01", "Sales", "Customers");

        Assert.Empty(TableDesignerColumnProperties.Build(model, model.Rows[0], Localize));
        Assert.Empty(TableDesignerColumnProperties.Build(model, null, Localize));
    }

    [Fact]
    public void DLG008_6_IsIdentityOnIntColumn_ScriptsIdentity11()
    {
        var model = ModelWith(("CustomerId", "int"), ("Name", "nvarchar(50)"));
        Assert.Equal(PropertyEditorKind.Choice,
            Get(TableDesignerColumnProperties.Build(model, model.Rows[0], Localize), "IsIdentity").Editor);

        var result = TableDesignerColumnProperties.Apply(model, 0, TableDesignerColumnProperties.IsIdentity, TableDesignerColumnProperties.Yes);

        Assert.True(result.Succeeded);
        Assert.True(model.Rows[0].IsIdentity);
        Assert.False(model.Rows[0].AllowNulls);
        Assert.Equal("CustomerId int NOT NULL IDENTITY (1, 1)", TableDesignerScript.ColumnDefinition(model.Rows[0], model.TableName));
        Assert.Equal(
            "CREATE TABLE dbo.Customers\n\t(\n\tCustomerId int NOT NULL IDENTITY (1, 1),\n\tName nvarchar(50) NULL\n\t)  ON [PRIMARY]\n",
            TableDesignerScript.CreateTable(model));

        var entries = TableDesignerColumnProperties.Build(model, model.Rows[0], Localize);
        Assert.Equal("Yes", Get(entries, "IdentitySpecification").Value);
        Assert.Equal("1", Get(entries, "IdentitySeed").Value);
        Assert.Equal("1", Get(entries, "IdentityIncrement").Value);
        Assert.Equal(PropertyEditorKind.ReadOnly, Get(entries, "AllowNulls").Editor);
    }

    [Fact]
    public void IdentitySeedAndIncrementAreScriptedAndBlankMeansOne()
    {
        var model = ModelWith(("Id", "bigint"));
        model.SetIsIdentity(0, true);

        Assert.True(TableDesignerColumnProperties.Apply(model, 0, "IdentitySeed", "100").Succeeded);
        Assert.True(TableDesignerColumnProperties.Apply(model, 0, "IdentityIncrement", "-5").Succeeded);
        Assert.Equal("Id bigint NOT NULL IDENTITY (100, -5)", TableDesignerScript.ColumnDefinition(model.Rows[0], "T"));

        Assert.True(TableDesignerColumnProperties.Apply(model, 0, "IdentitySeed", " ").Succeeded);
        Assert.Equal(1, model.Rows[0].IdentitySeed);
        Assert.Equal(TableDesignerEditErrorKind.InvalidIdentityValue,
            TableDesignerColumnProperties.Apply(model, 0, "IdentityIncrement", "0").ErrorKind);
        Assert.Equal(TableDesignerEditErrorKind.InvalidIdentityValue,
            TableDesignerColumnProperties.Apply(model, 0, "IdentitySeed", "abc").ErrorKind);
    }

    [Theory]
    [InlineData("int", true)]
    [InlineData("bigint", true)]
    [InlineData("smallint", true)]
    [InlineData("tinyint", true)]
    [InlineData("decimal(10, 0)", true)]
    [InlineData("numeric(18, 0)", true)]
    [InlineData("decimal(10, 2)", false)]
    [InlineData("nvarchar(50)", false)]
    [InlineData("uniqueidentifier", false)]
    public void IdentityIsOfferedOnlyForIntegerAndZeroScaleDecimalTypes(string type, bool allowed)
    {
        var model = ModelWith(("Id", type));

        var result = model.SetIsIdentity(0, true);

        Assert.Equal(allowed, result.Succeeded);
        Assert.Equal(allowed, model.Rows[0].IsIdentity);
        if (!allowed)
            Assert.Equal(TableDesignerEditErrorKind.IdentityNotAllowed, result.ErrorKind);
    }

    [Fact]
    public void OnlyOneIdentityColumnPerTable()
    {
        var model = ModelWith(("A", "int"), ("B", "int"));
        model.SetIsIdentity(0, true);

        model.SetIsIdentity(1, true);

        Assert.False(model.Rows[0].IsIdentity);
        Assert.True(model.Rows[1].IsIdentity);
    }

    [Fact]
    public void ChangingTypeToNonNumericClearsIdentity()
    {
        var model = ModelWith(("A", "int"));
        model.SetIsIdentity(0, true);

        model.CommitDataType(0, "varchar(10)");

        Assert.False(model.Rows[0].IsIdentity);
    }

    [Fact]
    public void IdentityColumnCannotAllowNulls()
    {
        var model = ModelWith(("A", "int"));
        model.SetIsIdentity(0, true);

        model.SetAllowNulls(0, true);

        Assert.False(model.Rows[0].AllowNulls);
    }

    [Fact]
    public void LengthPrecisionScaleAndCondensedTypeEditTheDataType()
    {
        var model = ModelWith(("Name", "nvarchar(50)"), ("Amount", "decimal(18, 0)"), ("At", "datetime2(7)"));

        Assert.True(TableDesignerColumnProperties.Apply(model, 0, "Length", "120").Succeeded);
        Assert.Equal("nvarchar(120)", model.Rows[0].DataType);
        Assert.True(TableDesignerColumnProperties.Apply(model, 0, "Length", "max").Succeeded);
        Assert.Equal("nvarchar(MAX)", model.Rows[0].DataType);
        Assert.Equal("-1", Get(TableDesignerColumnProperties.Build(model, model.Rows[0], Localize), "Size").Value);
        Assert.Equal(TableDesignerEditErrorKind.InvalidDataType,
            TableDesignerColumnProperties.Apply(model, 0, "Length", "5000").ErrorKind);
        Assert.Equal("nvarchar(MAX)", model.Rows[0].DataType);

        Assert.True(TableDesignerColumnProperties.Apply(model, 1, "Precision", "10").Succeeded);
        Assert.True(TableDesignerColumnProperties.Apply(model, 1, "Scale", "2").Succeeded);
        Assert.Equal("decimal(10, 2)", model.Rows[1].DataType);

        Assert.True(TableDesignerColumnProperties.Apply(model, 2, "Scale", "3").Succeeded);
        Assert.Equal("datetime2(3)", model.Rows[2].DataType);

        Assert.True(TableDesignerColumnProperties.Apply(model, 2, "CondensedDataType", "varchar(20)").Succeeded);
        Assert.Equal("varchar(20)", model.Rows[2].DataType);
        Assert.True(TableDesignerColumnProperties.Apply(model, 2, "DataType", "int").Succeeded);
        Assert.Equal("int", model.Rows[2].DataType);
    }

    [Fact]
    public void DefaultCollationSparseRowGuidAndComputedAreScripted()
    {
        var model = ModelWith(("CreatedAt", "datetime2(7)"), ("Code", "varchar(10)"), ("Id", "uniqueidentifier"),
            ("Note", "nvarchar(100)"), ("Total", "int"));

        TableDesignerColumnProperties.Apply(model, 0, "AllowNulls", "No");
        TableDesignerColumnProperties.Apply(model, 0, "DefaultValue", "(sysutcdatetime())");
        TableDesignerColumnProperties.Apply(model, 1, "Collation", "Latin1_General_CI_AS");
        TableDesignerColumnProperties.Apply(model, 2, "RowGuid", "Yes");
        TableDesignerColumnProperties.Apply(model, 3, "IsSparse", "Yes");
        TableDesignerColumnProperties.Apply(model, 4, "Formula", "Price * Quantity");
        TableDesignerColumnProperties.Apply(model, 4, "IsPersisted", "Yes");

        Assert.Equal("CreatedAt datetime2(7) NOT NULL CONSTRAINT DF_Customers_CreatedAt DEFAULT (sysutcdatetime())",
            TableDesignerScript.ColumnDefinition(model.Rows[0], model.TableName));
        Assert.Equal("Code varchar(10) COLLATE Latin1_General_CI_AS NULL", TableDesignerScript.ColumnDefinition(model.Rows[1], model.TableName));
        Assert.Equal("Id uniqueidentifier NULL ROWGUIDCOL", TableDesignerScript.ColumnDefinition(model.Rows[2], model.TableName));
        Assert.Equal("Note nvarchar(100) SPARSE NULL", TableDesignerScript.ColumnDefinition(model.Rows[3], model.TableName));
        Assert.Equal("Total AS (Price * Quantity) PERSISTED", TableDesignerScript.ColumnDefinition(model.Rows[4], model.TableName));

        var computed = TableDesignerColumnProperties.Build(model, model.Rows[4], Localize);
        Assert.Equal(PropertyEditorKind.ReadOnly, Get(computed, "DataType").Editor);
        Assert.Equal("Price * Quantity", Get(computed, "ComputedColumnSpecification").Value);

        Assert.Equal(TableDesignerEditErrorKind.RowGuidNotAllowed,
            TableDesignerColumnProperties.Apply(model, 1, "RowGuid", "Yes").ErrorKind);
        TableDesignerColumnProperties.Apply(model, 1, "Collation", "<database default>", databaseDefaultCollation: "<database default>");
        Assert.Null(model.Rows[1].Collation);
        TableDesignerColumnProperties.Apply(model, 1, "Collation", "Latin1_General_BIN");
        TableDesignerColumnProperties.Apply(model, 1, "Collation", "");
        Assert.Null(model.Rows[1].Collation);
    }

    [Fact]
    public void EditingAPropertyMarksTheDesignerModified()
    {
        var model = new TableDesignerModel("srv01", "Sales", "Customers", isNewTable: false);
        model.CommitColumnName(0, "Name");
        Assert.True(model.IsModified);
        var description = model.SetDescription(0, "Customer name");

        Assert.True(description.Succeeded);
        Assert.Equal("Customer name", model.Rows[0].Description);
    }

    [Theory]
    [InlineData("int", 4)]
    [InlineData("nchar(10)", 20)]
    [InlineData("varchar(MAX)", -1)]
    [InlineData("decimal(18, 0)", 9)]
    [InlineData("datetime2(7)", 8)]
    [InlineData("time(2)", 3)]
    [InlineData("uniqueidentifier", 16)]
    public void SizeMatchesSysColumnsMaxLength(string type, int size)
    {
        Assert.True(TableDesignerDataTypeCatalog.TryParse(type, out var spec));
        Assert.Equal(size, TableDesignerDataTypeCatalog.ByteSize(spec));
    }

    [Fact]
    public void ScriptQuotesIrregularIdentifiers()
    {
        var model = ModelWith(("Order Date", "date"));
        model.TableName = "Sales Orders";

        Assert.StartsWith("CREATE TABLE dbo.[Sales Orders]\n", TableDesignerScript.CreateTable(model), StringComparison.Ordinal);
        Assert.Equal("[Order Date] date NULL", TableDesignerScript.ColumnDefinition(model.Rows[0], model.TableName));
    }
}
