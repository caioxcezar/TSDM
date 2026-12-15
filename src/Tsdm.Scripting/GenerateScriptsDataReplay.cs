using System.Globalization;
using System.Text;
using Tsdm.Core;

namespace Tsdm.Scripting;

/// <summary>Builds transactional data-only replay against the destination's existing foreign keys.</summary>
internal static class GenerateScriptsDataReplay
{
    public static IReadOnlyList<GenerateScriptsUnit> BuildOutput(
        IReadOnlyList<GenerateScriptsUnit> units, GenerateScriptsSmoConfiguration configuration)
    {
        var tables = units.Where(unit => unit.Kind != GenerateScriptsUnitKind.DatabaseContext)
            .GroupBy(unit => (unit.SchemaName, unit.ObjectName))
            .Where(group => group.All(unit => !unit.Failed))
            .ToArray();
        var output = units.Where(unit => unit.Kind == GenerateScriptsUnitKind.DatabaseContext).ToList();
        bool removesRows = configuration.DropAndCreate != GenerateScriptsDropAndCreate.ScriptCreate;
        if (configuration is { Target: GenerateScriptsTargetKind.ScriptFile, FileMode: GenerateScriptsFileMode.OneFilePerObject })
        {
            foreach (var group in tables)
            {
                var tableSteps = group.Where(unit => unit.Batches.Count > 0).ToArray();
                if (tableSteps.Length > 0)
                    output.Add(tableSteps[0] with { Batches = [BuildBatch(tableSteps, removesRows)] });
            }
        }
        else
        {
            var successfulTables = tables.Select(group => group.Key).ToHashSet();
            var steps = units.Where(unit => unit.Kind != GenerateScriptsUnitKind.DatabaseContext &&
                                            successfulTables.Contains((unit.SchemaName, unit.ObjectName)) &&
                                            unit.Batches.Count > 0).ToArray();
            if (steps.Length > 0)
                output.Add(steps[0] with { Batches = [BuildBatch(steps, removesRows)] });
        }

        return output;
    }

    private static string BuildBatch(IReadOnlyList<GenerateScriptsUnit> steps, bool removesRows)
    {
        var text = new StringBuilder();
        if (removesRows)
        {
            // An object-level DENY can hide incoming foreign keys even with database-wide VIEW DEFINITION.
            // SQL Server bypasses permission checks for the effective dbo user.
            text.AppendLine("IF ISNULL(DATABASE_PRINCIPAL_ID(), 0) <> ISNULL(DATABASE_PRINCIPAL_ID(N'dbo'), -1)");
            text.AppendLine(CultureInfo.InvariantCulture, $"    THROW 50000, {Literal(Localizer.CoreText("GenerateScriptsReplayRequiresDbo"))}, 1;");
        }

        text.AppendLine("""
            SET ROWCOUNT 0;
            SET IMPLICIT_TRANSACTIONS OFF;
            SET XACT_ABORT ON;
            BEGIN TRY
                BEGIN TRANSACTION;
                DECLARE @TsdmTables TABLE (id int PRIMARY KEY);
                INSERT @TsdmTables (id)
                SELECT DISTINCT OBJECT_ID(names.name, N'U')
                FROM (VALUES
            """);
        var names = steps.Select(unit => SmoTemplateGenerator.QuoteObjectName(unit.SchemaName, unit.ObjectName))
            .Distinct(StringComparer.Ordinal);
        text.AppendJoin(",\n", names.Select(name => $"        ({Literal(name)})")).AppendLine();
        text.AppendLine("""
                ) AS names(name)
                WHERE OBJECT_ID(names.name, N'U') IS NOT NULL;

                DECLARE @TsdmForeignKeys TABLE (id int PRIMARY KEY, ddl nvarchar(1024), untrusted bit);
                INSERT @TsdmForeignKeys (id, ddl, untrusted)
                SELECT fk.object_id,
                    N'ALTER TABLE ' + QUOTENAME(OBJECT_SCHEMA_NAME(fk.parent_object_id)) +
                    N'.' + QUOTENAME(OBJECT_NAME(fk.parent_object_id)) + N' ',
                    fk.is_not_trusted
                FROM sys.foreign_keys AS fk
                JOIN @TsdmTables AS referenced ON referenced.id = fk.referenced_object_id
            """);
        if (!removesRows)
            text.AppendLine("    JOIN @TsdmTables AS referencing ON referencing.id = fk.parent_object_id");
        text.AppendLine("""
                WHERE fk.is_disabled = 0;

                DECLARE @TsdmSql nvarchar(max);
                SELECT @TsdmSql = STRING_AGG(CONVERT(nvarchar(max),
                    saved.ddl + N'NOCHECK CONSTRAINT ' + QUOTENAME(fk.name) + N';'), NCHAR(10))

                FROM @TsdmForeignKeys AS saved JOIN sys.foreign_keys AS fk ON fk.object_id = saved.id;
                EXEC sys.sp_executesql @TsdmSql;
            """);

        foreach (var step in steps)
        {
            // Keep SMO's SET statements in scope for all of the INSERT batches for this table.
            var statements = step.Batches.Select(batch => batch.StartsWith("INSERT ", StringComparison.Ordinal)
                ? $"EXEC sys.sp_executesql {Literal(batch)};"
                : batch);
            text.AppendLine(CultureInfo.InvariantCulture, $"    EXEC sys.sp_executesql {Literal(string.Join('\n', statements))};");
        }

        text.AppendLine("""
                SELECT @TsdmSql = STRING_AGG(CONVERT(nvarchar(max),
                    saved.ddl + N'WITH CHECK CHECK CONSTRAINT ' + QUOTENAME(fk.name) + N';' +
                    CASE WHEN saved.untrusted = 1 THEN
                        saved.ddl + N'NOCHECK CONSTRAINT ' + QUOTENAME(fk.name) + N';' +
                        saved.ddl + N'CHECK CONSTRAINT ' + QUOTENAME(fk.name) + N';'
                    ELSE N'' END), NCHAR(10))
                FROM @TsdmForeignKeys AS saved JOIN sys.foreign_keys AS fk ON fk.object_id = saved.id;
                EXEC sys.sp_executesql @TsdmSql;
                COMMIT TRANSACTION;
            END TRY
            BEGIN CATCH
                IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
                THROW;
            END CATCH;
            """);
        // Scope the replay's SET options to the batch, including when the caller cancels it.
        string activeTransaction = Literal(Localizer.CoreText("GenerateScriptsReplayActiveTransaction"));
        return $"""
            IF @@TRANCOUNT <> 0
            BEGIN
                RAISERROR(N'%s', 16, 1, {activeTransaction});
                RETURN;
            END;
            EXEC sys.sp_executesql {Literal(text.ToString())};
            """;
    }

    private static string Literal(string value) => $"N'{value.Replace("'", "''", StringComparison.Ordinal)}'";
}
