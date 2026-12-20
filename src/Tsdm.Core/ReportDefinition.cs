using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tsdm.Core;

/// <summary>Object Explorer node kind a standard report runs against (P2-016 §4, §7 Behavior 2).</summary>
public enum ReportScope
{
    Server,
    Database
}

/// <summary>How a report value is formatted with the client locale (P2-016 §7 Behavior 5).</summary>
public enum ReportValueFormat
{
    Text,
    Integer,
    Decimal,
    Megabytes,
    Percent,
    DateTime
}

/// <summary>Kind of a layout block in a report page (P2-016 §4).</summary>
public enum ReportBlockKind
{
    Heading,
    KeyValue,
    Table,
    PieChart
}

/// <summary>Node-context values passed to every report query as SQL parameters (P2-016 §7 Behavior 1).</summary>
public static class ReportParameters
{
    public const string ServerName = "ServerName";
    public const string DatabaseName = "DatabaseName";
}

/// <summary>One named read-only query of a report.</summary>
public sealed record ReportQuery(string Name, string Sql);

/// <summary>A labeled value or column of a report block. <see cref="Label"/> is a resource key.</summary>
public sealed record ReportField(string Label, string Column, ReportValueFormat Format = ReportValueFormat.Text);

/// <summary>One layout block. Text-bearing properties hold resource keys, never display text (ADR-0002).</summary>
public sealed record ReportBlock(
    ReportBlockKind Kind,
    string? Title = null,
    string? Query = null,
    IReadOnlyList<ReportField>? Fields = null,
    bool Collapsible = false,
    bool Expanded = true,
    string? LabelColumn = null,
    string? ValueColumn = null,
    IReadOnlyList<string>? LabelKeys = null)
{
    public IReadOnlyList<ReportField> Items => Fields ?? [];

    /// <summary>When set, a pie chart's label column holds one of these resource keys instead of display text.</summary>
    public IReadOnlyList<string> SliceLabelKeys => LabelKeys ?? [];
}

/// <summary>A declarative standard report: parameters from the node context, queries and layout blocks
/// (P2-016 §7 Behavior 1). The reference app's report-definition file format is not used.</summary>
public sealed record ReportDefinition(
    string Id,
    ReportScope Scope,
    string Title,
    string Permission,
    IReadOnlyList<string> Parameters,
    IReadOnlyList<ReportQuery> Queries,
    IReadOnlyList<ReportBlock> Blocks,
    bool RequiresDefaultTrace = false)
{
    /// <summary>Every resource key the definition displays.</summary>
    public IEnumerable<string> ResourceKeys =>
        Blocks.SelectMany(block => block.Items.Select(item => item.Label)
                .Concat(block.SliceLabelKeys)
                .Prepend(block.Title ?? string.Empty))
            .Prepend(Title)
            .Where(key => key.Length > 0)
            .Distinct(StringComparer.Ordinal);
}

/// <summary>Parses and validates the JSON report-definition format.</summary>
public static class ReportDefinitionParser
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    /// <exception cref="FormatException">The JSON is malformed or the definition is inconsistent.</exception>
    public static ReportDefinition Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        DefinitionDto dto;
        try
        {
            dto = JsonSerializer.Deserialize<DefinitionDto>(json, Options)
                ?? throw new FormatException("The report definition is empty.");
        }
        catch (JsonException error)
        {
            throw new FormatException(error.Message, error);
        }

        var id = Required(dto.Id, "id");
        var title = Required(dto.Title, "title");
        var scope = dto.Scope ?? throw new FormatException($"Report '{id}' has no scope.");
        var parameters = dto.Parameters ?? [];
        foreach (var parameter in parameters)
        {
            if (parameter is not (ReportParameters.ServerName or ReportParameters.DatabaseName))
                throw new FormatException($"Report '{id}' declares unknown parameter '{parameter}'.");
            if (parameter == ReportParameters.DatabaseName && scope != ReportScope.Database)
                throw new FormatException($"Report '{id}' uses {parameter} outside a database scope.");
        }

        var queries = (dto.Queries ?? []).Select(query =>
            new ReportQuery(Required(query.Name, "queries[].name"), Required(query.Sql, "queries[].sql"))).ToArray();
        if (queries.Length == 0)
            throw new FormatException($"Report '{id}' has no queries.");
        if (queries.Select(query => query.Name).Distinct(StringComparer.Ordinal).Count() != queries.Length)
            throw new FormatException($"Report '{id}' repeats a query name.");

        var blocks = (dto.Blocks ?? []).Select(block => ToBlock(id, block, queries)).ToArray();
        if (blocks.Length == 0)
            throw new FormatException($"Report '{id}' has no layout blocks.");

        return new ReportDefinition(id, scope, title, dto.Permission ?? string.Empty, parameters, queries, blocks,
            dto.RequiresDefaultTrace ?? false);
    }

    private static ReportBlock ToBlock(string id, BlockDto dto, IReadOnlyList<ReportQuery> queries)
    {
        var kind = dto.Type ?? throw new FormatException($"Report '{id}' has a block without a type.");
        if (kind == ReportBlockKind.Heading)
            return new ReportBlock(kind, Title: Required(dto.Title, "blocks[].title"));

        var query = Required(dto.Query, "blocks[].query");
        if (!queries.Any(candidate => candidate.Name == query))
            throw new FormatException($"Report '{id}' references unknown query '{query}'.");

        var fields = (dto.Fields ?? []).Select(field => new ReportField(
            Required(field.Label, "fields[].label"),
            Required(field.Column, "fields[].column"),
            field.Format ?? ReportValueFormat.Text)).ToArray();
        switch (kind)
        {
            case ReportBlockKind.KeyValue or ReportBlockKind.Table when fields.Length == 0:
                throw new FormatException($"Report '{id}' has a {kind} block without fields.");
            case ReportBlockKind.PieChart:
                return new ReportBlock(kind, dto.Title, query,
                    LabelColumn: Required(dto.LabelColumn, "blocks[].labelColumn"),
                    ValueColumn: Required(dto.ValueColumn, "blocks[].valueColumn"),
                    LabelKeys: dto.LabelKeys);
            default:
                return new ReportBlock(kind, dto.Title, query, fields,
                    Collapsible: dto.Collapsible ?? false, Expanded: dto.Expanded ?? true);
        }
    }

    private static string Required(string? value, string name) =>
        string.IsNullOrWhiteSpace(value) ? throw new FormatException($"The report property '{name}' is required.") : value;

    private sealed class DefinitionDto
    {
        [JsonPropertyName("$schema")] public string? Schema { get; set; }
        public string? Id { get; set; }
        public ReportScope? Scope { get; set; }
        public string? Title { get; set; }
        public string? Permission { get; set; }
        public string[]? Parameters { get; set; }
        public QueryDto[]? Queries { get; set; }
        public BlockDto[]? Blocks { get; set; }
        public bool? RequiresDefaultTrace { get; set; }
    }

    private sealed class QueryDto
    {
        public string? Name { get; set; }
        public string? Sql { get; set; }
    }

    private sealed class BlockDto
    {
        public ReportBlockKind? Type { get; set; }
        public string? Title { get; set; }
        public string? Query { get; set; }
        public FieldDto[]? Fields { get; set; }
        public bool? Collapsible { get; set; }
        public bool? Expanded { get; set; }
        public string? LabelColumn { get; set; }
        public string? ValueColumn { get; set; }
        public string[]? LabelKeys { get; set; }
    }

    private sealed class FieldDto
    {
        public string? Label { get; set; }
        public string? Column { get; set; }
        public ReportValueFormat? Format { get; set; }
    }
}
