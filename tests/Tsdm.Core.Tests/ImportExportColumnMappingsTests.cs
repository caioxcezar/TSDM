using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public sealed class ImportExportColumnMappingsTests
{
    private static readonly ImportExportColumn[] Customer =
    [
        new("CustomerID", "int", false, IsIdentity: true),
        new("AccountNumber", "varchar(10)", true),
        new("Name", "nvarchar(50)", false),
        new("Total", "decimal(10,2)", true)
    ];

    [Fact]
    public void P2010_7_NewTableCopiesEverySourceColumnWithItsNameTypeAndNullability()
    {
        var mappings = ImportExportColumnMappings.Create("[Sales].[Customer]", Customer, new("dbo", "CustomerNew"), null);

        Assert.True(mappings.IsNewTable);
        Assert.Equal(ImportExportTableAction.Create, mappings.Action);
        Assert.Equal([ImportExportTableAction.Create], mappings.AvailableActions);
        Assert.False(mappings.DropAndRecreate);
        Assert.Equal(["CustomerID", "AccountNumber", "Name", "Total"], mappings.Columns.Select(column => column.Destination));
        Assert.Equal(["int", "varchar(10)", "nvarchar(50)", "decimal(10, 2)"], mappings.Columns.Select(column => column.Type));
        Assert.Equal([false, true, false, true], mappings.Columns.Select(column => column.Nullable));
        Assert.Equal("""
            CREATE TABLE [dbo].[CustomerNew] (
                [CustomerID] int NOT NULL,
                [AccountNumber] varchar(10) NULL,
                [Name] nvarchar(50) NOT NULL,
                [Total] decimal(10, 2) NULL
            )
            """.ReplaceLineEndings("\n"), mappings.CreateTableSql);
        Assert.Null(mappings.Validate());
    }

    [Fact]
    public void P2010_6_IgnoredColumnIsNotCopied()
    {
        var mappings = ImportExportColumnMappings.Create("[Sales].[Customer]", Customer, new("dbo", "CustomerNew"), null)
            .WithDestination(1, null);

        Assert.True(mappings.Columns[1].IsIgnored);
        Assert.Equal(["CustomerID", "Name", "Total"], mappings.Copied.Select(column => column.Destination));
        Assert.DoesNotContain("AccountNumber", mappings.CreateTableSql, StringComparison.Ordinal);
        Assert.Equal(new object?[] { 7, "Ada", 12.5m }, mappings.Project([7, "AW00000007", "Ada", 12.5m]));
        Assert.Null(mappings.Validate());
    }

    [Fact]
    public void P2010_6_ExistingTableIgnoresUnmatchedSourceColumnsAndSkipsUnwritableDestinationColumns()
    {
        ImportExportColumn[] existing =
        [
            new("customerid", "int", false, IsIdentity: true),
            new("NAME", "nvarchar(100)", true),
            new("Total", "money", true, IsComputed: true),
            new("Version", "timestamp", false)
        ];
        var mappings = ImportExportColumnMappings.Create("[Sales].[Customer]", Customer, new("dbo", "Customer"), existing);

        Assert.False(mappings.IsNewTable);
        Assert.Null(mappings.CreateTableSql);
        Assert.Equal(ImportExportTableAction.Append, mappings.Action);
        Assert.Equal([ImportExportTableAction.DeleteRows, ImportExportTableAction.Append], mappings.AvailableActions);
        Assert.Equal(ImportExportTableAction.Append, mappings.WithAction(ImportExportTableAction.Create).Action);
        Assert.Equal(ImportExportTableAction.DeleteRows, mappings.WithAction(ImportExportTableAction.DeleteRows).Action);
        // Computed and rowversion columns cannot be loaded, so they are neither matched nor offered.
        Assert.Equal(["customerid", "NAME"], mappings.DestinationChoices);
        Assert.Equal(["customerid", null, "NAME", null], mappings.Columns.Select(column => column.Destination));
        Assert.Equal("nvarchar(100)", mappings.Columns[2].Type);
        Assert.True(mappings.Columns[2].Nullable);
        Assert.Equal(["customerid", "NAME"], mappings.Copied.Select(column => column.Destination));
        Assert.Equal(new object?[] { 7, "Ada" }, mappings.Project([7, "AW00000007", "Ada", 12.5m]));

        // Mapping a column takes the existing column's definition; the table's columns are not edited.
        var remapped = mappings.WithDestination(1, "name").WithDestination(2, null);
        Assert.Equal(("NAME", "nvarchar(100)"), (remapped.Columns[1].Destination, remapped.Columns[1].Type));
        Assert.Same(remapped, remapped.WithType(1, "int"));
        Assert.Same(remapped, remapped.WithNullable(1, false));
        Assert.False(remapped.TryWithArgument(1, TableDesignerTypeArgument.Length, "10", out _));
        Assert.Null(remapped.Validate());
        Assert.Equal(new ImportExportMappingProblem(ImportExportMappingProblemKind.UnknownColumn, "Missing"),
            remapped.WithDestination(2, "Missing").Validate());
    }

    [Fact]
    public void P2010_ColumnMappingsRejectNothingMappedDuplicatesBadNamesAndTypes()
    {
        var mappings = ImportExportColumnMappings.Create("[Query]", Customer, new("dbo", "Query"), null);

        var none = Enumerable.Range(0, Customer.Length).Aggregate(mappings, (current, row) => current.WithDestination(row, null));
        Assert.Equal(ImportExportMappingProblemKind.NothingMapped, none.Validate()!.Kind);
        Assert.Equal(new ImportExportMappingProblem(ImportExportMappingProblemKind.DuplicateDestination, "name"),
            mappings.WithDestination(3, "name").Validate());
        Assert.Equal(ImportExportMappingProblemKind.InvalidColumnName, mappings.WithDestination(0, "").Validate()!.Kind);
        Assert.Equal(ImportExportMappingProblemKind.InvalidColumnName,
            mappings.WithDestination(0, new string('x', 129)).Validate()!.Kind);
        Assert.Equal(new ImportExportMappingProblem(ImportExportMappingProblemKind.InvalidType, "Name"),
            mappings.WithType(2, "varchar(9000)").Validate());
    }

    [Fact]
    public void P2010_NewTableTypeSizePrecisionAndScaleAreEditable()
    {
        var mappings = ImportExportColumnMappings.Create("[Query]", Customer, new("dbo", "Query"), null);

        Assert.Equal(new ImportExportTypeParts("varchar", "10", "", ""), ImportExportColumnMappings.TypeParts(mappings.Columns[1].Type));
        Assert.Equal(new ImportExportTypeParts("decimal", "", "10", "2"), ImportExportColumnMappings.TypeParts(mappings.Columns[3].Type));
        Assert.Equal(new ImportExportTypeParts("int", "", "", ""), ImportExportColumnMappings.TypeParts("int"));

        var changed = mappings.WithType(0, "varchar");
        Assert.Equal("varchar(50)", changed.Columns[0].Type);
        Assert.True(changed.TryWithArgument(0, TableDesignerTypeArgument.Length, "max", out changed));
        Assert.Equal("varchar(MAX)", changed.Columns[0].Type);
        Assert.Equal("max", ImportExportColumnMappings.TypeParts(changed.Columns[0].Type).Size);
        Assert.True(changed.TryWithArgument(3, TableDesignerTypeArgument.Scale, "4", out changed));
        Assert.Equal("decimal(10, 4)", changed.Columns[3].Type);
        Assert.False(changed.TryWithArgument(3, TableDesignerTypeArgument.Length, "4", out _));
        Assert.False(changed.TryWithArgument(1, TableDesignerTypeArgument.Length, "lots", out _));
        changed = changed.WithNullable(2, true).WithDestination(2, "FullName");
        Assert.Contains("[FullName] nvarchar(50) NULL", changed.CreateTableSql, StringComparison.Ordinal);

        // An ignored row keeps its type, so mapping it again restores the column as it was.
        var restored = changed.WithDestination(2, null).WithDestination(2, "Name");
        Assert.Equal(("Name", "nvarchar(50)"), (restored.Columns[2].Destination, restored.Columns[2].Type));
    }

    [Fact]
    public void P2010_EditedCreateTableSqlIsKeptUntilAutoGenerate()
    {
        var mappings = ImportExportColumnMappings.Create("[Query]", Customer, new("dbo", "Query"), null);
        const string edited = "CREATE TABLE [dbo].[Query] ([CustomerID] int NOT NULL PRIMARY KEY)";

        var custom = mappings.WithCreateTableSql(edited);
        Assert.Equal(edited, custom.CreateTableSql);
        Assert.Equal(edited, custom.WithDestination(1, null).CreateTableSql);
        Assert.DoesNotContain("PRIMARY KEY", custom.GeneratedCreateTableSql, StringComparison.Ordinal);
        Assert.Null(custom.WithCreateTableSql(custom.GeneratedCreateTableSql).EditedCreateTableSql);
        Assert.Null(custom.WithCreateTableSql("  ").EditedCreateTableSql);
    }

    [Fact]
    public void P2010_NewTableStoresRowversionAsBinaryAndKeepsUnknownSourceTypes()
    {
        ImportExportColumn[] source = [new("Version", "timestamp", false), new("Shape", "dbo.Polygon", true)];
        var mappings = ImportExportColumnMappings.Create("[Query]", source, new("dbo", "Query"), null);

        Assert.Equal(["binary(8)", "dbo.Polygon"], mappings.Columns.Select(column => column.Type));
        Assert.Null(mappings.Validate());
        Assert.Equal(new ImportExportTypeParts("dbo.Polygon", "", "", ""), ImportExportColumnMappings.TypeParts("dbo.Polygon"));
    }

    [Fact]
    public void P2010_7_FlatFileColumnsStartAsVarchar50()
    {
        var path = Path.Combine(Path.GetTempPath(), $"tsdm-mappings-{Guid.NewGuid():N}.csv");
        File.WriteAllText(path, "Id,Name\n1,Ada\n2,Grace\n");
        try
        {
            var columns = ImportExportColumnMappings.FlatFileColumns(FlatFileSample.Read(path, TestContext.Current.CancellationToken));
            Assert.Equal([new("Id", "varchar(50)", true), new ImportExportColumn("Name", "varchar(50)", true)], columns);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
