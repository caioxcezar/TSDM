using System.ComponentModel;

namespace Tsdm.Core;

public enum PropertyEditorKind
{
    ReadOnly,
    Text,
    Choice,
    Boolean,
    Dialog
}

public sealed record PropertyChoice(string Value, string Label);

public sealed record PropertyCategory(string Id, string Label);

public sealed class PropertyGridEntry(
    string id, string label, PropertyCategory category, string description, string value,
    PropertyEditorKind editor = PropertyEditorKind.ReadOnly, string? defaultValue = null,
    IReadOnlyList<PropertyChoice>? choices = null, string? parentId = null) : INotifyPropertyChanged
{
    private string _value = value;

    public string Id { get; } = id;
    public string Label { get; } = label;
    public PropertyCategory Category { get; } = category;
    public string Description { get; } = description;
    public PropertyEditorKind Editor { get; } = editor;
    public IReadOnlyList<PropertyChoice> Choices { get; } = choices?.ToArray() ?? [];

    /// <summary>Id of the expandable parent row this entry is nested under, or null for a top-level row.</summary>
    public string? ParentId { get; } = parentId;
    public bool CanReset => Editor != PropertyEditorKind.ReadOnly && defaultValue is not null;

    public string Value
    {
        get => _value;
        set
        {
            if (value is null || string.Equals(_value, value, StringComparison.Ordinal))
                return;

            _value = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public void Reset()
    {
        if (CanReset)
            Value = defaultValue!;
    }
}
