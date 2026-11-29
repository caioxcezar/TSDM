using System.Globalization;

namespace Tsdm.Core;

/// <summary>Builds the Column Properties grid for the active Table Designer row and applies its edits
/// (DLG-008 §4, §5, §11 #4, #6).</summary>
public static class TableDesignerColumnProperties
{
    public const string GeneralCategoryId = "General";
    public const string TableDesignerCategoryId = "TableDesigner";

    /// <summary>Stable value of a Yes/No editor; labels are localized.</summary>
    public const string Yes = "Yes";
    public const string No = "No";

    public const string Name = "Name";
    public const string AllowNulls = "AllowNulls";
    public const string DataType = "DataType";
    public const string DefaultValue = "DefaultValue";
    public const string Length = "Length";
    public const string Precision = "Precision";
    public const string Scale = "Scale";
    public const string Collation = "Collation";
    public const string ComputedColumnSpecification = "ComputedColumnSpecification";
    public const string Formula = "Formula";
    public const string IsPersisted = "IsPersisted";
    public const string CondensedDataType = "CondensedDataType";
    public const string Description = "Description";
    public const string Deterministic = "Deterministic";
    public const string Indexable = "Indexable";
    public const string IsColumnSet = "IsColumnSet";
    public const string Size = "Size";
    public const string IdentitySpecification = "IdentitySpecification";
    public const string IsIdentity = "IsIdentity";
    public const string IdentityIncrement = "IdentityIncrement";
    public const string IdentitySeed = "IdentitySeed";
    public const string IsSparse = "IsSparse";
    public const string RowGuid = "RowGuid";
    public const string FullTextSpecification = "FullTextSpecification";
    public const string HasNonSqlServerSubscriber = "HasNonSqlServerSubscriber";
    public const string IsDtsPublished = "IsDtsPublished";
    public const string IsMergePublished = "IsMergePublished";
    public const string IsNotForReplication = "IsNotForReplication";
    public const string IsReplicated = "IsReplicated";

    /// <summary>Resource key of a property label; the description uses the same key plus <c>Description</c>.</summary>
    public static string ResourceKey(string id) => "TableDesignerProperty" + id;

    /// <summary>Returns the entries for <paramref name="column"/>, or none for the empty new-column row.</summary>
    public static IReadOnlyList<PropertyGridEntry> Build(
        TableDesignerModel model, TableDesignerColumn? column, Func<string, string> localize)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(localize);
        if (column is null || column.IsPlaceholder)
            return [];

        var general = new PropertyCategory(GeneralCategoryId, localize("TableDesignerCategoryGeneral"));
        var designer = new PropertyCategory(TableDesignerCategoryId, localize("TableDesignerCategoryTableDesigner"));
        var yesNo = new[] { new PropertyChoice(Yes, localize("TableDesignerYes")), new PropertyChoice(No, localize("TableDesignerNo")) };
        var spec = column.DataTypeSpec;
        var computed = column.IsComputed;

        string YesNo(bool value) => value ? Yes : No;
        string YesNoText(bool value) => value ? localize("TableDesignerYes") : localize("TableDesignerNo");
        string Number(int? value) => (value ?? 0).ToString(CultureInfo.InvariantCulture);

        PropertyGridEntry Entry(string id, PropertyCategory category, string value, PropertyEditorKind editor,
            IReadOnlyList<PropertyChoice>? choices = null, string? parent = null) =>
            new(id, localize(ResourceKey(id)), category, localize(ResourceKey(id) + "Description"), value, editor,
                choices: choices, parentId: parent);

        PropertyGridEntry Flag(string id, bool value, bool editable, string? parent = null, PropertyCategory? category = null) => editable
            ? Entry(id, category ?? designer, YesNo(value), PropertyEditorKind.Choice, yesNo, parent)
            : Entry(id, category ?? designer, YesNoText(value), PropertyEditorKind.ReadOnly, parent: parent);

        PropertyGridEntry Argument(string id, TableDesignerTypeArgument argument, string value)
        {
            var editable = !computed && TableDesignerDataTypeCatalog.SupportsArgument(spec, argument);
            return Entry(id, general, editable ? value : Number(0), editable ? PropertyEditorKind.Text : PropertyEditorKind.ReadOnly);
        }

        var dataTypeChoices = TableDesignerDataTypeCatalog.BaseTypeNames
            .Concat(model.AvailableDataTypes.Where(type => type.Contains(TableDesignerDataTypeCatalog.UserDefinedTypeSeparator, StringComparison.Ordinal)))
            .Select(type => new PropertyChoice(type, type))
            .ToArray();
        var identityAllowed = !computed && TableDesignerDataTypeCatalog.SupportsIdentity(spec);
        var lengthText = spec is { IsMax: true } ? "MAX" : Number(spec?.Length);
        var size = TableDesignerDataTypeCatalog.ByteSize(spec);

        return
        [
            Entry(Name, general, column.ColumnName, PropertyEditorKind.Text),
            Flag(AllowNulls, column.AllowNulls, !column.IsPrimaryKey && !column.IsIdentity, category: general),
            computed
                ? Entry(DataType, general, string.Empty, PropertyEditorKind.ReadOnly)
                : Entry(DataType, general, spec?.BaseType ?? string.Empty, PropertyEditorKind.Choice, dataTypeChoices),
            Entry(DefaultValue, general, column.DefaultValue, computed ? PropertyEditorKind.ReadOnly : PropertyEditorKind.Text),
            Argument(Length, TableDesignerTypeArgument.Length, lengthText),
            Argument(Precision, TableDesignerTypeArgument.Precision, Number(spec?.Precision)),
            Argument(Scale, TableDesignerTypeArgument.Scale, Number(spec?.Scale)),

            TableDesignerDataTypeCatalog.SupportsCollation(spec) && !computed
                ? Entry(Collation, designer, column.Collation ?? localize("TableDesignerCollationDatabaseDefault"), PropertyEditorKind.Text)
                : Entry(Collation, designer, string.Empty, PropertyEditorKind.ReadOnly),
            Entry(ComputedColumnSpecification, designer, column.ComputedFormula, PropertyEditorKind.ReadOnly),
            Entry(Formula, designer, column.ComputedFormula, PropertyEditorKind.Text, parent: ComputedColumnSpecification),
            Flag(IsPersisted, column.IsPersisted, computed, ComputedColumnSpecification),
            Entry(CondensedDataType, designer, computed ? string.Empty : column.DataType,
                computed ? PropertyEditorKind.ReadOnly : PropertyEditorKind.Text),
            Entry(Description, designer, column.Description, PropertyEditorKind.Text),
            Flag(Deterministic, true, false),
            Flag(Indexable, TableDesignerDataTypeCatalog.IsIndexable(spec), false),
            Flag(IsColumnSet, false, false),
            Entry(Size, designer, size?.ToString(CultureInfo.InvariantCulture) ?? string.Empty, PropertyEditorKind.ReadOnly),
            Entry(IdentitySpecification, designer, YesNoText(column.IsIdentity), PropertyEditorKind.ReadOnly),
            Flag(IsIdentity, column.IsIdentity, identityAllowed, IdentitySpecification),
            IdentityValue(IdentityIncrement, column.IdentityIncrement),
            IdentityValue(IdentitySeed, column.IdentitySeed),
            Flag(IsSparse, column.IsSparse, !computed && !column.IsIdentity && !column.IsPrimaryKey),
            Flag(RowGuid, column.IsRowGuid, TableDesignerDataTypeCatalog.SupportsRowGuid(spec)),
            Flag(FullTextSpecification, false, false),
            Flag(HasNonSqlServerSubscriber, false, false),
            Flag(IsDtsPublished, false, false),
            Flag(IsMergePublished, false, false),
            Flag(IsNotForReplication, false, false),
            Flag(IsReplicated, false, false)
        ];

        PropertyGridEntry IdentityValue(string id, long value) => column.IsIdentity
            ? Entry(id, designer, value.ToString(CultureInfo.InvariantCulture), PropertyEditorKind.Text, parent: IdentitySpecification)
            : Entry(id, designer, string.Empty, PropertyEditorKind.ReadOnly, parent: IdentitySpecification);
    }

    /// <summary>Applies an edited property value to the row at <paramref name="rowIndex"/>.</summary>
    /// <param name="databaseDefaultCollation">The displayed database-default collation marker, which clears the collation.</param>
    public static TableDesignerEditResult Apply(
        TableDesignerModel model, int rowIndex, string id, string? value, string? databaseDefaultCollation = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(id);
        var flag = string.Equals(value, Yes, StringComparison.Ordinal);

        switch (id)
        {
            case Name:
                return model.CommitColumnName(rowIndex, value);
            case AllowNulls:
                model.SetAllowNulls(rowIndex, flag);
                return TableDesignerEditResult.Ok;
            case DataType:
            case CondensedDataType:
                return model.CommitDataType(rowIndex, value);
            case DefaultValue:
                return model.SetDefaultValue(rowIndex, value);
            case Length:
                return model.SetTypeArgument(rowIndex, TableDesignerTypeArgument.Length, value);
            case Precision:
                return model.SetTypeArgument(rowIndex, TableDesignerTypeArgument.Precision, value);
            case Scale:
                return model.SetTypeArgument(rowIndex, TableDesignerTypeArgument.Scale, value);
            case Collation:
                return model.SetCollation(rowIndex,
                    string.Equals(value?.Trim(), databaseDefaultCollation, StringComparison.Ordinal) ? null : value);
            case Formula:
                return model.SetComputedFormula(rowIndex, value);
            case IsPersisted:
                return model.SetIsPersisted(rowIndex, flag);
            case Description:
                return model.SetDescription(rowIndex, value);
            case IsIdentity:
                return model.SetIsIdentity(rowIndex, flag);
            case IdentityIncrement:
                return model.SetIdentityIncrement(rowIndex, value);
            case IdentitySeed:
                return model.SetIdentitySeed(rowIndex, value);
            case IsSparse:
                return model.SetIsSparse(rowIndex, flag);
            case RowGuid:
                return model.SetIsRowGuid(rowIndex, flag);
            default:
                return TableDesignerEditResult.Ok;
        }
    }
}
