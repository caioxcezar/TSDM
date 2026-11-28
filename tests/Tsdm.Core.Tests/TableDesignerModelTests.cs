using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class TableDesignerModelTests
{
    [Fact]
    public void DLG008_1_NewTableTitleAndEmptyGridDefaults()
    {
        var first = new TableDesignerModel("srv01", "Sales", TableDesignerModel.DefaultNewTableName(1));
        var second = new TableDesignerModel("srv01", "Sales", TableDesignerModel.DefaultNewTableName(2));

        Assert.Equal("srv01.Sales - dbo.Table_1", first.Title);
        Assert.Equal("srv01.Sales - dbo.Table_2", second.Title);
        Assert.True(first.IsNewTable);
        Assert.False(first.IsModified);
        Assert.Single(first.Rows);
        Assert.True(first.Rows[0].IsPlaceholder);
        Assert.Equal(string.Empty, first.Rows[0].ColumnName);
        Assert.Equal(string.Empty, first.Rows[0].DataType);
        Assert.False(first.Rows[0].AllowNulls);
        Assert.Empty(first.DefinedColumns);
    }

    [Fact]
    public void DLG008_2_CommitColumnNamePopulatesDefaultNchar10AndAllowNulls()
    {
        var model = new TableDesignerModel("srv01", "Sales", TableDesignerModel.DefaultNewTableName(1));

        var result = model.CommitColumnName(0, "CustomerName");

        Assert.True(result.Succeeded);
        Assert.True(model.IsModified);
        Assert.Equal(2, model.Rows.Count);
        Assert.False(model.Rows[0].IsPlaceholder);
        Assert.Equal("CustomerName", model.Rows[0].ColumnName);
        Assert.Equal("nchar(10)", model.Rows[0].DataType);
        Assert.True(model.Rows[0].AllowNulls);
        Assert.NotNull(model.Rows[0].DataTypeSpec);
        Assert.Equal("nchar", model.Rows[0].DataTypeSpec!.BaseType);
        Assert.Equal(10, model.Rows[0].DataTypeSpec!.Length);

        Assert.True(model.Rows[1].IsPlaceholder);
        Assert.Equal(string.Empty, model.Rows[1].ColumnName);
        Assert.Equal(string.Empty, model.Rows[1].DataType);
        Assert.False(model.Rows[1].AllowNulls);
    }

    [Fact]
    public void DLG008_3_StandardTypeListHasDefaultSizesAndAcceptsTypedValues()
    {
        Assert.Equal(36, TableDesignerDataTypeCatalog.StandardTypes.Count);
        Assert.Contains("bigint", TableDesignerDataTypeCatalog.StandardTypes);
        Assert.Contains("binary(50)", TableDesignerDataTypeCatalog.StandardTypes);
        Assert.Contains("char(10)", TableDesignerDataTypeCatalog.StandardTypes);
        Assert.Contains("datetime2(7)", TableDesignerDataTypeCatalog.StandardTypes);
        Assert.Contains("datetimeoffset(7)", TableDesignerDataTypeCatalog.StandardTypes);
        Assert.Contains("decimal(18, 0)", TableDesignerDataTypeCatalog.StandardTypes);
        Assert.Contains("int", TableDesignerDataTypeCatalog.StandardTypes);
        Assert.Contains("nchar(10)", TableDesignerDataTypeCatalog.StandardTypes);
        Assert.Contains("numeric(18, 0)", TableDesignerDataTypeCatalog.StandardTypes);
        Assert.Contains("nvarchar(50)", TableDesignerDataTypeCatalog.StandardTypes);
        Assert.Contains("nvarchar(MAX)", TableDesignerDataTypeCatalog.StandardTypes);
        Assert.Contains("time(7)", TableDesignerDataTypeCatalog.StandardTypes);
        Assert.Contains("varbinary(50)", TableDesignerDataTypeCatalog.StandardTypes);
        Assert.Contains("varbinary(MAX)", TableDesignerDataTypeCatalog.StandardTypes);
        Assert.Contains("varchar(50)", TableDesignerDataTypeCatalog.StandardTypes);
        Assert.Contains("varchar(MAX)", TableDesignerDataTypeCatalog.StandardTypes);
        Assert.Contains("xml", TableDesignerDataTypeCatalog.StandardTypes);

        foreach (var standard in TableDesignerDataTypeCatalog.StandardTypes)
        {
            Assert.True(TableDesignerDataTypeCatalog.TryParse(standard, out var spec), $"Failed to parse {standard}");
            Assert.Equal(standard, spec.FormattedText);
        }

        var model = new TableDesignerModel("srv01", "Sales", "Table_1");
        model.CommitColumnName(0, "Email");

        Assert.True(model.CommitDataType(0, "varchar(120)").Succeeded);
        Assert.Equal("varchar(120)", model.Rows[0].DataType);
        Assert.Equal("varchar", model.Rows[0].DataTypeSpec!.BaseType);
        Assert.Equal(120, model.Rows[0].DataTypeSpec!.Length);

        Assert.True(model.CommitDataType(0, "decimal(10,2)").Succeeded);
        Assert.Equal("decimal(10, 2)", model.Rows[0].DataType);
        Assert.Equal(10, model.Rows[0].DataTypeSpec!.Precision);
        Assert.Equal(2, model.Rows[0].DataTypeSpec!.Scale);

        Assert.True(model.CommitDataType(0, "nvarchar(max)").Succeeded);
        Assert.Equal("nvarchar(MAX)", model.Rows[0].DataType);
        Assert.True(model.Rows[0].DataTypeSpec!.IsMax);

        Assert.True(model.CommitDataType(0, "datetime2(3)").Succeeded);
        Assert.Equal("datetime2(3)", model.Rows[0].DataType);
        Assert.Equal(3, model.Rows[0].DataTypeSpec!.Scale);
    }

    [Fact]
    public void DLG008_UserDefinedTypesFormattedAsNameColonSchemaAndAccepted()
    {
        var phone = TableDesignerDataTypeCatalog.FormatUserDefinedType("Phone", "dbo");
        Assert.Equal("Phone:dbo", phone);

        var model = new TableDesignerModel("srv01", "Sales", "Table_1", userDefinedTypes: [phone]);
        Assert.Equal(phone, model.AvailableDataTypes[^1]);

        model.CommitColumnName(0, "HomePhone");
        var result = model.CommitDataType(0, "phone:dbo");
        Assert.True(result.Succeeded);
        Assert.Equal("Phone:dbo", model.Rows[0].DataType);
        Assert.True(model.Rows[0].DataTypeSpec!.IsUserDefined);
    }

    [Theory]
    [InlineData("notatype")]
    [InlineData("varchar(0)")]
    [InlineData("varchar(8001)")]
    [InlineData("nvarchar(4001)")]
    [InlineData("char(MAX)")]
    [InlineData("nchar(MAX)")]
    [InlineData("int(10)")]
    [InlineData("decimal(39, 0)")]
    [InlineData("decimal(5, 10)")]
    [InlineData("time(8)")]
    [InlineData("float(54)")]
    public void DLG008_InvalidDataTypesAreRejectedAndKeepPreviousValue(string invalidType)
    {
        var model = new TableDesignerModel("srv01", "Sales", "Table_1");
        model.CommitColumnName(0, "Amount");

        var result = model.CommitDataType(0, invalidType);
        Assert.False(result.Succeeded);
        Assert.Equal(TableDesignerEditErrorKind.InvalidDataType, result.ErrorKind);
        Assert.Equal("nchar(10)", model.Rows[0].DataType);
    }

    [Fact]
    public void DLG008_DuplicateEmptyAndTooLongColumnNamesAreRejected()
    {
        var model = new TableDesignerModel("srv01", "Sales", "Table_1");
        Assert.True(model.CommitColumnName(0, "CustomerId").Succeeded);

        var duplicate = model.CommitColumnName(1, "customerid");
        Assert.False(duplicate.Succeeded);
        Assert.Equal(TableDesignerEditErrorKind.DuplicateColumnName, duplicate.ErrorKind);
        Assert.True(model.Rows[1].IsPlaceholder);

        var empty = model.CommitColumnName(0, "   ");
        Assert.False(empty.Succeeded);
        Assert.Equal(TableDesignerEditErrorKind.EmptyColumnName, empty.ErrorKind);
        Assert.Equal("CustomerId", model.Rows[0].ColumnName);

        var tooLong = model.CommitColumnName(1, new string('a', TableDesignerModel.MaxColumnNameLength + 1));
        Assert.False(tooLong.Succeeded);
        Assert.Equal(TableDesignerEditErrorKind.ColumnNameTooLong, tooLong.ErrorKind);
    }

    [Fact]
    public void DLG008_InsertAndDeleteColumnsMaintainTrailingPlaceholder()
    {
        var model = new TableDesignerModel("srv01", "Sales", "Table_1");
        model.CommitColumnName(0, "Id");
        model.CommitColumnName(1, "Name");
        Assert.Equal(3, model.Rows.Count);

        var inserted = model.InsertColumnAbove(1);
        Assert.Equal(1, inserted);
        Assert.Equal(4, model.Rows.Count);
        Assert.True(model.CommitColumnName(1, "Code").Succeeded);
        Assert.Equal("nchar(10)", model.Rows[1].DataType);
        Assert.True(model.Rows[1].AllowNulls);
        Assert.Equal(4, model.Rows.Count);

        model.SelectRow(1);
        Assert.True(model.CanDeleteSelectedColumns());
        Assert.Equal(1, model.DeleteSelectedColumns());
        Assert.Equal(["Id", "Name"], model.DefinedColumns.Select(c => c.ColumnName).ToArray());
        Assert.True(model.Rows[^1].IsPlaceholder);

        model.SelectRow(model.Rows.Count - 1);
        Assert.False(model.CanDeleteSelectedColumns());
        Assert.Equal(0, model.DeleteSelectedColumns());
    }
}
