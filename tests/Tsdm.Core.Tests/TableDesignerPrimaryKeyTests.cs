using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class TableDesignerPrimaryKeyTests
{
    private static TableDesignerModel CreateModel(params (string Name, string Type)[] columns)
    {
        var model = new TableDesignerModel("srv01", "Sales", TableDesignerModel.DefaultNewTableName(1));
        for (var i = 0; i < columns.Length; i++)
        {
            Assert.True(model.CommitColumnName(i, columns[i].Name).Succeeded);
            Assert.True(model.CommitDataType(i, columns[i].Type).Succeeded);
        }

        return model;
    }

    [Fact]
    public void DLG008_5_SetPrimaryKeyMarksRowAndUnchecksAllowNulls()
    {
        var model = CreateModel(("CustomerId", "int"), ("Name", "nvarchar(50)"));
        model.SelectRow(0);
        Assert.True(model.Rows[0].AllowNulls);
        Assert.False(model.ActiveRowIsPrimaryKey);
        Assert.True(model.CanTogglePrimaryKey());

        Assert.True(model.TogglePrimaryKey());

        Assert.True(model.Rows[0].IsPrimaryKey);
        Assert.False(model.Rows[0].AllowNulls);
        Assert.False(model.Rows[1].IsPrimaryKey);
        Assert.True(model.Rows[1].AllowNulls);
        Assert.True(model.ActiveRowIsPrimaryKey);
        Assert.True(model.IsModified);

        // Allow Nulls stays cleared on a key column.
        model.SetAllowNulls(0, true);
        Assert.False(model.Rows[0].AllowNulls);
    }

    [Fact]
    public void DLG008_5_SetPrimaryKeyOnMultipleSelectedRowsBuildsCompositeKeyAndReplacesOldKey()
    {
        var model = CreateModel(("A", "int"), ("B", "int"), ("C", "int"));
        model.SelectRow(2);
        model.TogglePrimaryKey();
        Assert.True(model.Rows[2].IsPrimaryKey);

        model.SelectRow(0);
        model.SelectRow(1, extendRange: true);
        model.TogglePrimaryKey();

        Assert.Equal(["A", "B"], model.PrimaryKeyColumns.Select(c => c.ColumnName));
        Assert.False(model.Rows[2].IsPrimaryKey);
    }

    [Fact]
    public void DLG008_RemovePrimaryKeyOnKeyRowClearsWholeKeyAndKeepsAllowNullsUnchecked()
    {
        var model = CreateModel(("A", "int"), ("B", "int"));
        model.SelectRow(0);
        model.SelectRow(1, extendRange: true);
        model.TogglePrimaryKey();

        model.SelectRow(1);
        Assert.True(model.ActiveRowIsPrimaryKey);
        Assert.True(model.TogglePrimaryKey());

        Assert.Empty(model.PrimaryKeyColumns);
        Assert.False(model.ActiveRowIsPrimaryKey);
        Assert.False(model.Rows[0].AllowNulls);
    }

    [Fact]
    public void DLG008_SetPrimaryKeyIgnoresPlaceholderAndComputedRows()
    {
        var model = CreateModel(("A", "int"));
        model.SelectRow(1);
        Assert.False(model.CanTogglePrimaryKey());
        Assert.False(model.TogglePrimaryKey());

        model.SetComputedFormula(0, "(1)");
        model.SelectRow(0);
        Assert.False(model.CanTogglePrimaryKey());
    }

    [Fact]
    public void DLG008_NullablePrimaryKeyCandidatesListsSelectedNullableColumns()
    {
        var model = CreateModel(("A", "int"), ("B", "int"));
        model.SetAllowNulls(1, false);
        model.SelectRow(0);
        model.SelectRow(1, extendRange: true);

        Assert.Equal(["A"], model.NullablePrimaryKeyCandidates().Select(c => c.ColumnName));
    }

    [Fact]
    public void DLG008_9_NewTableScriptAddsPrimaryKeyConstraintAfterCreateTable()
    {
        var model = CreateModel(("CustomerId", "int"), ("Name", "nvarchar(50)"));
        model.SetIsIdentity(0, true);
        model.SelectRow(0);
        model.TogglePrimaryKey();
        model.SetDescription(1, "Customer's name");
        model.TableName = "Customers";

        var batches = TableDesignerScript.NewTableBatches(model);

        Assert.Equal(3, batches.Count);
        Assert.Equal(
            "CREATE TABLE dbo.Customers\n\t(\n\tCustomerId int NOT NULL IDENTITY (1, 1),\n\tName nvarchar(50) NULL\n\t)  ON [PRIMARY]\n",
            batches[0]);
        Assert.Equal("ALTER TABLE dbo.Customers ADD CONSTRAINT PK_Customers PRIMARY KEY CLUSTERED (CustomerId)\n", batches[1]);
        Assert.Equal(
            "EXECUTE sp_addextendedproperty N'MS_Description', N'Customer''s name', N'SCHEMA', N'dbo', N'TABLE', N'Customers', N'COLUMN', N'Name'\n",
            batches[2]);
        Assert.EndsWith("GO\n", TableDesignerScript.NewTableScript(model), StringComparison.Ordinal);
    }

    [Fact]
    public void DLG008_NewTableScriptWithoutKeyHasOnlyCreateTable()
    {
        var model = CreateModel(("Id", "int"));
        Assert.Null(TableDesignerScript.AddPrimaryKey(model));
        Assert.Single(TableDesignerScript.NewTableBatches(model));
    }

    [Fact]
    public void DLG008_PrimaryKeyNameIsBracketQuotedWhenIrregular()
    {
        var model = CreateModel(("Order Id", "int"));
        model.SelectRow(0);
        model.TogglePrimaryKey();
        model.TableName = "Order Lines";

        Assert.Equal(
            "ALTER TABLE dbo.[Order Lines] ADD CONSTRAINT [PK_Order Lines] PRIMARY KEY CLUSTERED ([Order Id])\n",
            TableDesignerScript.AddPrimaryKey(model));
    }

    [Fact]
    public void DLG008_7_CompleteSaveRenamesClearsModifiedAndMarksExisting()
    {
        var model = CreateModel(("Id", "int"));
        Assert.True(model.IsModified);
        Assert.True(model.HasNamedColumns);

        model.CompleteSave("Customers");

        Assert.Equal("srv01.Sales - dbo.Customers", model.Title);
        Assert.False(model.IsNewTable);
        Assert.False(model.IsModified);
    }

    [Fact]
    public void DLG008_SaveTimeoutFollowsDesignerOptions()
    {
        Assert.Equal(30, TableDesignerSaveOptions.CommandTimeoutSeconds(null));
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var settings = new SettingsStore(new AppPaths(temp.FullName, temp.FullName, temp.FullName, temp.FullName), _ => { });
            settings.Set(SettingsStore.DesignerTransactionTimeoutSeconds, 90);
            Assert.Equal(90, TableDesignerSaveOptions.CommandTimeoutSeconds(settings));
            settings.Set(SettingsStore.DesignerOverrideConnectionTimeout, false);
            Assert.Null(TableDesignerSaveOptions.CommandTimeoutSeconds(settings));
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }
}
