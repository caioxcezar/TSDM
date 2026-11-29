using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class TableDesignerRecreationTests
{
    private static TableDesignerModel Customers() => TableDesignerModel.OpenExisting("srv", "Sales", "dbo", "Customers", new(
        [
            new("CustomerId", "int", AllowNulls: false, IsIdentity: true),
            new("Name", "nvarchar(100)", DefaultValue: "(N'')", DefaultConstraint: "DF_Customers_Name",
                Description: "Full name"),
            new("Score", "int")
        ],
        [], "PK_Customers", ["CustomerId"]));

    private static TableDesignerModel InsertMiddle(TableDesignerModel model)
    {
        var row = model.InsertColumnAbove(1);
        Assert.True(model.CommitColumnName(row, "Email").Succeeded);
        Assert.True(model.CommitDataType(row, "nvarchar(256)").Succeeded);
        return model;
    }

    private static readonly TableDesignerRecreationSource Source = new(
        DataSpace: "PRIMARY",
        Indexes:
        [
            new("PK_Customers", [new("CustomerId")], IsPrimaryKey: true, IsUnique: true, IsClustered: true, DataSpace: "PRIMARY"),
            new("IX_Customers_Name", [new("Name", IsDescending: true), new("Score", IsIncluded: true)],
                Filter: "([Score]>(0))", FillFactor: 80, DataSpace: "PRIMARY")
        ],
        CheckConstraints: [new("CK_Customers_Score", "([Score]>=(0))")],
        ForeignKeys:
        [
            new("FK_Orders_Customers", "dbo", "Orders", ["CustomerId"], "dbo", "Customers", ["CustomerId"],
                DeleteAction: "CASCADE")
        ],
        Triggers: [new("TR_Customers", "CREATE TRIGGER dbo.TR_Customers ON dbo.Customers AFTER INSERT AS SET NOCOUNT ON", IsDisabled: true,
            Orders: [new("First", "INSERT")])],
        Permissions: [new("GRANT", "SELECT", "reader"), new("DENY", "UPDATE", "reader", "Score")],
        ExtendedProperties:
        [
            new("dbo", "Customers", "MS_Description", "Customer table"),
            new("dbo", "Customers", "MS_Description", "Full name", "COLUMN", "Name"),
            new("dbo", "Customers", "Owner", "sales", "INDEX", "IX_Customers_Name")
        ]);

    [Fact]
    public void DLG008_9_InsertInTheMiddleRequiresRecreation()
    {
        Assert.True(TableDesignerScript.PlanChanges(InsertMiddle(Customers())).RequiresRecreation);
    }

    [Fact]
    public void DLG008_9_RecreationCopiesDataIntoTemporaryTableAndRecreatesDependents()
    {
        var batches = TableDesignerScript.PlanRecreation(InsertMiddle(Customers()), Source);

        Assert.Equal([
            "ALTER TABLE dbo.Orders DROP CONSTRAINT FK_Orders_Customers\n",
            "ALTER TABLE dbo.Customers DROP CONSTRAINT DF_Customers_Name\n",
            "CREATE TABLE dbo.Tmp_Customers\n\t(\n\tCustomerId int NOT NULL IDENTITY (1, 1),\n\tEmail nvarchar(256) NULL,\n" +
                "\tName nvarchar(100) NULL CONSTRAINT DF_Customers_Name DEFAULT (N''),\n\tScore int NULL\n\t)  ON [PRIMARY]\n",
            "SET IDENTITY_INSERT dbo.Tmp_Customers ON\nINSERT INTO dbo.Tmp_Customers (CustomerId, Name, Score)\n" +
                "\tSELECT CustomerId, Name, Score FROM dbo.Customers WITH (HOLDLOCK TABLOCKX)\n" +
                "SET IDENTITY_INSERT dbo.Tmp_Customers OFF\n",
            "DROP TABLE dbo.Customers\n",
            "EXECUTE sys.sp_rename N'[dbo].[Tmp_Customers]', N'Customers', N'OBJECT'\n",
            "ALTER TABLE dbo.Customers ADD CONSTRAINT PK_Customers PRIMARY KEY CLUSTERED (CustomerId ASC) ON [PRIMARY]\n",
            "CREATE NONCLUSTERED INDEX IX_Customers_Name ON dbo.Customers (Name DESC) INCLUDE (Score) WHERE ([Score]>(0)) " +
                "WITH (FILLFACTOR = 80) ON [PRIMARY]\n",
            "ALTER TABLE dbo.Customers WITH CHECK ADD CONSTRAINT CK_Customers_Score CHECK ([Score]>=(0))\n",
            "ALTER TABLE dbo.Orders WITH CHECK ADD CONSTRAINT FK_Orders_Customers FOREIGN KEY (CustomerId) " +
                "REFERENCES dbo.Customers (CustomerId) ON DELETE CASCADE\n",
            "CREATE TRIGGER dbo.TR_Customers ON dbo.Customers AFTER INSERT AS SET NOCOUNT ON\n",
            "DISABLE TRIGGER dbo.TR_Customers ON dbo.Customers\n",
            "EXECUTE sys.sp_settriggerorder N'dbo.TR_Customers', N'First', N'INSERT'\n",
            "GRANT SELECT ON dbo.Customers TO reader\n",
            "DENY UPDATE ON dbo.Customers (Score) TO reader\n",
            "EXECUTE sys.sp_addextendedproperty N'MS_Description', N'Customer table', N'SCHEMA', N'dbo', N'TABLE', N'Customers'\n",
            "EXECUTE sys.sp_addextendedproperty N'MS_Description', N'Full name', N'SCHEMA', N'dbo', N'TABLE', N'Customers', " +
                "N'COLUMN', N'Name'\n",
            "EXECUTE sys.sp_addextendedproperty N'Owner', N'sales', N'SCHEMA', N'dbo', N'TABLE', N'Customers', " +
                "N'INDEX', N'IX_Customers_Name'\n"
        ], batches);
    }

    [Fact]
    public void DLG008_9_RecreationUsesFinalNamesAndSkipsObjectsOnDeletedColumns()
    {
        var model = InsertMiddle(Customers());
        Assert.True(model.CommitColumnName(2, "FullName").Succeeded);
        model.DeleteColumns([3]);
        model.SetDescription(2, "Display name");

        var batches = TableDesignerScript.PlanRecreation(model, Source);

        Assert.Contains("\tFullName nvarchar(100) NULL CONSTRAINT DF_Customers_Name DEFAULT (N'')\n", batches[2], StringComparison.Ordinal);
        Assert.DoesNotContain("Score", batches[2], StringComparison.Ordinal);
        Assert.Contains("INSERT INTO dbo.Tmp_Customers (CustomerId, FullName)\n\tSELECT CustomerId, Name FROM dbo.Customers", batches[3],
            StringComparison.Ordinal);
        Assert.DoesNotContain(batches, batch => batch.Contains("IX_Customers_Name", StringComparison.Ordinal));
        Assert.DoesNotContain(batches, batch => batch.StartsWith("DENY", StringComparison.Ordinal));
        Assert.DoesNotContain(batches, batch => batch.Contains("sp_rename N'[dbo].[Customers]", StringComparison.Ordinal));
        Assert.Equal([
            "EXECUTE sys.sp_addextendedproperty N'MS_Description', N'Full name', N'SCHEMA', N'dbo', N'TABLE', N'Customers', " +
                "N'COLUMN', N'FullName'\n",
            "EXECUTE sys.sp_updateextendedproperty N'MS_Description', N'Display name', N'SCHEMA', N'dbo', N'TABLE', " +
                "N'Customers', N'COLUMN', N'FullName'\n"
        ], batches.Skip(batches.Count - 2));
    }

    [Fact]
    public void DLG008_9_RenamedColumnsAreRenamedInStoredDefinitionsAndColumnLists()
    {
        var model = InsertMiddle(Customers());
        Assert.True(model.CommitColumnName(3, "Rating").Succeeded);
        Assert.True(model.CommitColumnName(2, "Score").Succeeded);

        var batches = TableDesignerScript.PlanRecreation(model, Source);

        Assert.Contains("\tScore nvarchar(100) NULL CONSTRAINT DF_Customers_Name DEFAULT (N''),\n\tRating int NULL\n", batches[2],
            StringComparison.Ordinal);
        Assert.Contains("INSERT INTO dbo.Tmp_Customers (CustomerId, Score, Rating)\n\tSELECT CustomerId, Name, Score FROM", batches[3],
            StringComparison.Ordinal);
        Assert.Contains("CREATE NONCLUSTERED INDEX IX_Customers_Name ON dbo.Customers (Score DESC) INCLUDE (Rating) " +
            "WHERE ([Rating]>(0)) WITH (FILLFACTOR = 80) ON [PRIMARY]\n", batches);
        Assert.Contains("ALTER TABLE dbo.Customers WITH CHECK ADD CONSTRAINT CK_Customers_Score CHECK ([Rating]>=(0))\n", batches);
        Assert.Contains("DENY UPDATE ON dbo.Customers (Rating) TO reader\n", batches);
    }

    [Fact]
    public void DLG008_9_UnchangedComputedFormulaFollowsRenamedColumns()
    {
        var model = TableDesignerModel.OpenExisting("srv", "Sales", "dbo", "Totals", new(
            [new("Amount", "int"), new("Doubled", "int", ComputedFormula: "([Amount]*(2))", IsPersisted: true)], []));
        Assert.True(model.CommitColumnName(0, "Price").Succeeded);
        var row = model.InsertColumnAbove(0);
        Assert.True(model.CommitColumnName(row, "Id").Succeeded);

        var create = TableDesignerScript.PlanRecreation(model, new())[0];

        Assert.Contains("\tDoubled AS (([Price]*(2))) PERSISTED\n", create, StringComparison.Ordinal);
    }

    [Fact]
    public void DLG008_9_ChangedPrimaryKeyIsCreatedFromTheDraft()
    {
        var model = InsertMiddle(Customers());
        model.SelectRow(3);
        model.TogglePrimaryKey();

        var batches = TableDesignerScript.PlanRecreation(model, Source);

        Assert.Contains("ALTER TABLE dbo.Customers ADD CONSTRAINT PK_Customers PRIMARY KEY CLUSTERED (Score ASC) ON [PRIMARY]\n",
            batches);
        Assert.DoesNotContain(batches, batch => batch.Contains("(CustomerId ASC)", StringComparison.Ordinal));
    }

    [Fact]
    public void DLG008_9_BlockedSourceCannotBePlanned()
    {
        Assert.Throws<InvalidOperationException>(() => TableDesignerScript.PlanRecreation(InsertMiddle(Customers()),
            new(TableDesignerRecreationBlocker.Partitioned)));
    }
}
