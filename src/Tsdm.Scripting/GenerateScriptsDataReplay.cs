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

    /// <summary>Opens a streamed transactional data-only replay batch on <paramref name="sink"/>.</summary>
    public static void WriteReplayHeader(
        IGenerateScriptsSink sink,
        GenerateScriptsUnitHeader batchUnit,
        IReadOnlyList<string> quotedTableNames,
        bool removesRows)
    {
        ArgumentNullException.ThrowIfNull(sink);
        ArgumentNullException.ThrowIfNull(batchUnit);
        ArgumentNullException.ThrowIfNull(quotedTableNames);

        sink.BeginBatch(batchUnit);
        string activeTransaction = Literal(Localizer.CoreText("GenerateScriptsReplayActiveTransaction"));
        sink.WriteBatchChunk($"""
            IF @@TRANCOUNT <> 0
            BEGIN
                RAISERROR(N'%s', 16, 1, {activeTransaction});
                RETURN;
            END;
            EXEC sys.sp_executesql N'
            """);

        var inner = new StringBuilder();
        AppendInnerHeader(inner, quotedTableNames, removesRows);
        WriteEscaped(sink, inner.ToString(), quoteRepeat: 2);
    }

    /// <summary>Streams one table step's batches into an open data-only replay batch. Returns
    /// <see langword="true"/> when at least one statement was written.</summary>
    public static bool WriteReplayStep(
        IGenerateScriptsSink sink,
        IEnumerable<string> batches,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sink);
        ArgumentNullException.ThrowIfNull(batches);

        bool opened = false;
        foreach (var rawBatch in batches)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(rawBatch))
                continue;

            if (!opened)
            {
                sink.WriteBatchChunk("    EXEC sys.sp_executesql N''");
                opened = true;
            }
            else
            {
                sink.WriteBatchChunk("\n");
            }

            if (rawBatch.StartsWith("INSERT ", StringComparison.Ordinal))
            {
                sink.WriteBatchChunk("EXEC sys.sp_executesql N''''");
                WriteEscaped(sink, rawBatch, quoteRepeat: 8);
                sink.WriteBatchChunk("'''';");
            }
            else
            {
                WriteEscaped(sink, rawBatch, quoteRepeat: 4);
            }
        }

        if (opened)
            sink.WriteBatchChunk("'';\n");

        return opened;
    }

    /// <summary>Closes an open streamed transactional data-only replay batch.</summary>
    public static void WriteReplayFooter(IGenerateScriptsSink sink)
    {
        ArgumentNullException.ThrowIfNull(sink);
        var inner = new StringBuilder();
        AppendInnerFooter(inner);
        WriteEscaped(sink, inner.ToString(), quoteRepeat: 2);
        sink.WriteBatchChunk("';");
        sink.EndBatch();
    }

    private static string BuildBatch(IReadOnlyList<GenerateScriptsUnit> steps, bool removesRows)
    {
        var text = new StringBuilder();
        var names = steps.Select(unit => SmoTemplateGenerator.QuoteObjectName(unit.SchemaName, unit.ObjectName))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        AppendInnerHeader(text, names, removesRows);

        foreach (var step in steps)
        {
            // Keep SMO's SET statements in scope for all of the INSERT batches for this table.
            var statements = step.Batches.Select(batch => batch.StartsWith("INSERT ", StringComparison.Ordinal)
                ? $"EXEC sys.sp_executesql {Literal(batch)};"
                : batch);
            text.AppendLine(CultureInfo.InvariantCulture, $"    EXEC sys.sp_executesql {Literal(string.Join('\n', statements))};");
        }

        AppendInnerFooter(text);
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

    private static void AppendInnerHeader(StringBuilder text, IReadOnlyList<string> quotedTableNames, bool removesRows)
    {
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
        text.AppendJoin(",\n", quotedTableNames.Select(name => $"        ({Literal(name)})")).AppendLine();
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
    }

    private static void AppendInnerFooter(StringBuilder text)
    {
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
    }

    private static void WriteEscaped(IGenerateScriptsSink sink, ReadOnlySpan<char> text, int quoteRepeat)
    {
        if (quoteRepeat <= 1)
        {
            sink.WriteBatchChunk(text);
            return;
        }

        ReadOnlySpan<char> quotes = quoteRepeat switch
        {
            2 => "''",
            4 => "''''",
            8 => "''''''''",
            _ => new string('\'', quoteRepeat)
        };

        int start = 0;
        while (start < text.Length)
        {
            int quote = text[start..].IndexOf('\'');
            if (quote < 0)
            {
                sink.WriteBatchChunk(text[start..]);
                break;
            }
            if (quote > 0)
                sink.WriteBatchChunk(text.Slice(start, quote));
            sink.WriteBatchChunk(quotes);
            start += quote + 1;
        }
    }

    private static string Literal(string value) => $"N'{value.Replace("'", "''", StringComparison.Ordinal)}'";
}
